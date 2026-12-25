using System;

namespace ShortFinal
{
    // What stands under the last kilometres to one runway end, and so how steep and how high to come in.
    // No Unity types. Heights are above the touchdown point.
    public sealed class Slopes
    {
        public const float Step = 100f, Range = 16000f; // metres
        public const float Steepest = 7f;               // degrees, more than any runway of the game needs
        public float Normal { get; private set; }       // degrees, when nothing is in the way
        private readonly float[] top = new float[(int)(Range / Step) + 1];
        private readonly float[] steep = new float[(int)(Range / Step) + 1], high = new float[(int)(Range / Step) + 1];
        private bool changed = true;

        public Slopes(float normal)
        {
            Normal = normal;
            for (int i = 0; i < top.Length; i++) top[i] = float.MinValue;
        }

        // Another style comes down another way. What stands there stays.
        public void Rebase(float normal)
        {
            if (Math.Abs(normal - Normal) < 0.01f) return;
            Normal = normal;
            changed = true;
        }

        public int Count { get { return top.Length; } }

        // The highest thing across the approach that many steps out, or MinValue where nobody looked.
        public float Highest(int i) { return top[i]; }

        // The highest thing across the approach that many steps before the touchdown point.
        public void Set(int i, float height)
        {
            top[i] = height;
            changed = true;
        }

        // Lowest height to fly over something: 50 m above it, or twice its height close in, where the path itself is lower.
        public static float Over(float height)
        {
            return height <= 0f ? 0f : Math.Min(height + 50f, height * 2f);
        }

        private int At(float along)
        {
            if (changed)
            {
                changed = false;
                float angle = Normal, level = Guidance.LevelHeight;
                for (int i = 0; i < top.Length; i++)
                {
                    float need = Over(top[i]);
                    if (i > 0) angle = Math.Max(angle, (float)(Math.Atan2(need, i * Step) * 180.0 / Math.PI));
                    level = Math.Max(level, need);
                    steep[i] = angle;
                    high[i] = level;
                }
            }
            return Math.Max(0, Math.Min(top.Length - 1, (int)Math.Ceiling(along / Step)));
        }

        // The glide path, in degrees, for joining it that far out: only as steep as what is still to be crossed asks for.
        public float Glide(float along) { return Math.Min(Steepest, steep[At(along)]); }

        // How high to fly until that path comes down to meet you.
        public float Level(float along) { return high[At(along)]; }

        // Even the steepest path runs too close to something.
        public bool Blocked(float along) { return steep[At(along)] > Steepest; }

        public float Height(float along) { return Guidance.ApproachHeight(along, Glide(along), Level(along)); }
    }

    // Hills on the way to final: how high to fly over them, and whether it is a good way to go at all.
    // Frame as in Guidance. No Unity types.
    public sealed class Relief
    {
        public delegate float Ground(float along, float right);

        private const float Wide = 250f; // look this far to either side: nobody flies exactly on the line
        public const float Warn = 20f;    // metres of Short worth telling the pilot about
        private const float Near = 1500f; // closer in the runway's surroundings are for the glide path to clear

        public Ground Top;      // highest thing thereabouts, metres above the touchdown point. NaN while not known
        public Slopes Slopes;   // null when there are none, as for ships and pads
        public float Normal = 3.434f; // glide path then, degrees
        public float Clear = 100f, Climb = 0.07f, Descend = 0.09f; // from Handling

        public float Need;      // lowest height to fly now to get over what is ahead with an easy climb
        public float Short;     // metres that even a full climb from here would be too low by, or 0
        public float Over;      // metres too high at the end after the last hill, or 0

        public void Set(Handling able)
        {
            Clear = able.Clear;
            Climb = able.Climb;
            Descend = able.Descend;
        }

        // Of the glide path, or the level part before it.
        public float Path(float along)
        {
            return Slopes != null ? Slopes.Height(along) : Guidance.ApproachHeight(along, Normal);
        }

        private float Highest(float along, float right)
        {
            float top = float.MinValue;
            for (int i = 0; i < 5; i++)
            {
                float at = Top(along + (i == 1 ? Wide : i == 2 ? -Wide : 0f), right + (i == 3 ? Wide : i == 4 ? -Wide : 0f));
                if (at > top) top = at; // never for NaN
            }
            return top;
        }

        // Follows a way given as points a step apart. above: height now. end: height to arrive with.
        // lead: metres flown before we could be climbing. final: they lead down the centreline, on the glide path from there on.
        public void Weigh(float[] along, float[] right, int count, float step, float above, float end, float lead, bool final)
        {
            Need = float.MinValue;
            Short = Over = 0f;
            float whole = (count - 1) * step;
            for (int i = 0; i < count; i++)
            {
                float done = i * step, left = whole - done, clear;
                if (final)
                {
                    if (along[i] < Near) continue;
                    // The glide path already allows for what is close to the centreline.
                    if (Slopes != null && along[i] <= Slopes.Range && Math.Abs(right[i]) < Beside(along[i])) continue;
                    clear = Path(along[i]) * 0.5f;
                }
                else clear = end * 0.5f + left * 0.03f; // closing in on the glide path, which is lower
                float top = Highest(along[i], right[i]);
                if (top == float.MinValue) continue;
                float floor = top + Math.Min(Clear, clear);
                Need = Math.Max(Need, floor - Climb * 0.5f * Math.Max(0f, done - lead));
                Short = Math.Max(Short, floor - above - Climb * done);
                Over = Math.Max(Over, floor - end - Descend * left);
            }
        }

        // Half the width that Slopes looks at.
        public static float Beside(float along)
        {
            return Math.Min(300f, 40f + along * 0.05f);
        }

        // What those are worth in metres flown, to compare ways.
        public float Cost()
        {
            return Short * 100f + Over * 20f;
        }
    }
}

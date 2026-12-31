using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace ShortFinal
{
    // Asks the game how high the ground and its buildings are where the way in leads. A little every frame, and remembered:
    // the map doesn't move, but the game's origin does, so everything is kept in global coordinates.
    internal static class Ground
    {
        private const float Big = 400f, Small = 100f; // squares for the way in, and for the last kilometres to a pad
        private const long Budget = 1000;             // microseconds a frame
        private const float PadLook = 4000f, SteepestPad = 12f;
        private static readonly Dictionary<long, float> big = new Dictionary<long, float>(), small = new Dictionary<long, float>(); // height above the sea, NaN until looked up
        private static readonly Queue<long> bigAsked = new Queue<long>(), smallAsked = new Queue<long>();
        private static readonly Stopwatch clock = new Stopwatch();
        private static LevelInfo map;
        private static bool failed;
        private static int looks;             // for the log: how many so far, and how long they took
        private static long spent, slowest;   // clock ticks

        private static readonly Relief relief = new Relief();
        private static readonly float[] along = new float[160], right = new float[160];
        private static Slopes slopes;
        private static int slopesVersion = -1, row; // of the runway selected, and how far we have looked down its approach
        private static float threshold, lastLook;
        private static GlobalPosition touch;
        private static Vector3 inbound, side;

        internal static bool On { get { return Selector.Terrain.Value && !failed && map != null; } }

        // The approach to the runway selected has been looked down to its end, so its glide path will not change any more.
        internal static bool Known { get { return !On || slopes == null || row >= slopes.Count; } }

        // Once a frame, whatever is selected.
        internal static void Work()
        {
            if (failed || !Selector.Terrain.Value) return;
            try
            {
                LevelInfo now = NetworkSceneSingleton<LevelInfo>.i;
                if (now != map)
                {
                    map = now;
                    big.Clear();
                    small.Clear();
                    bigAsked.Clear();
                    smallAsked.Clear();
                    slopesVersion = -1;
                    slopes = null;
                }
                if (map == null || Selector.Field == null) return;
                clock.Reset();
                clock.Start();
                long before = 0;
                while (clock.ElapsedTicks * 1000000L / Stopwatch.Frequency < Budget)
                {
                    if (slopes != null && row < slopes.Count) LookDown(row++);
                    else if (smallAsked.Count > 0) Look(small, smallAsked.Dequeue(), Small);
                    else if (bigAsked.Count > 0) Look(big, bigAsked.Dequeue(), Big);
                    else break;
                    long after = clock.ElapsedTicks;
                    looks++;
                    spent += after - before;
                    slowest = Math.Max(slowest, after - before);
                    before = after;
                }
            }
            catch (Exception ex)
            {
                failed = true;
                Selector.Log.LogError("Cannot look at the ground, guiding as if it were flat: " + ex);
            }
        }

        // Time to weigh the ways again? Twice a second is plenty.
        internal static bool Time()
        {
            if (UnityEngine.Time.unscaledTime - lastLook < 0.5f) return false;
            lastLook = UnityEngine.Time.unscaledTime;
            return true;
        }

        // The ground round a runway, seen from its touchdown point. Ships move, and have only sea under the last kilometres.
        internal static Relief Runway(Vector3 at, Vector3 course, float toThreshold, bool ship, Handling able, float normal)
        {
            if (!On) return null;
            Frame(at, course);
            if (slopesVersion != Selector.Version)
            {
                slopesVersion = Selector.Version;
                slopes = ship ? null : new Slopes(normal);
                threshold = toThreshold;
                row = 0;
            }
            if (slopes != null) slopes.Rebase(normal);
            relief.Top = Top;
            relief.Slopes = slopes;
            relief.Normal = normal;
            relief.Set(able);
            return relief;
        }

        // Straight in to a pad from here, for its heights. angle: the steeper glide path it takes to get over what is in the way.
        internal static Relief Pad(Vector3 at, Vector3 course, float distance, float above, float speed, Handling able, float normal, out float angle)
        {
            angle = normal;
            if (!On) return null;
            Frame(at, course);
            slopes = null;
            slopesVersion = -1;
            for (float a = 150f; a < Mathf.Min(distance, PadLook); a += Small)
            {
                float top = Mathf.Max(Near(a, 0f), Mathf.Max(Near(a, 50f), Near(a, -50f))); // NaN counts as nothing
                if (top > 0f) angle = Mathf.Max(angle, Mathf.Atan2(Mathf.Min(top + 30f, top * 1.5f), a) * Mathf.Rad2Deg);
            }
            angle = Mathf.Min(angle, Mathf.Max(normal, SteepestPad));
            relief.Top = Top;
            relief.Slopes = null;
            relief.Normal = angle;
            relief.Set(able);
            float step = Mathf.Max(300f, distance / (along.Length - 1));
            int count = 0;
            for (float done = 0f; done < distance && count < along.Length; done += step)
            {
                along[count] = distance - done;
                right[count++] = 0f;
            }
            if (count > 0) relief.Weigh(along, right, count, step, above, 0f, speed * 15f, true);
            else relief.Need = float.MinValue;
            return relief;
        }

        // What is under the approach selected, for showing it: heights above the touchdown point every 100 m.
        // Returns how many are known. Level with a runway counts what belongs to its own field.
        internal static int Profile(Target t, float[] heights)
        {
            if (!On || t == null || (t.Runway != null && slopesVersion != Selector.Version)) return 0;
            if (t.Runway != null && slopes != null)
            {
                int known = Math.Min(row, heights.Length);
                for (int i = 0; i < known; i++) heights[i] = slopes.Highest(i) == float.MinValue ? 0f : slopes.Highest(i);
                return known;
            }
            // Pads and ships' decks: from where they are now, as ships sail along the coast. Over the squares looked up before, so
            // only what is new costs anything. The sea, until somebody has looked.
            Airbase field = t.Runway != null ? t.Runway.airbase : Selector.Field;
            bool ship = field != null && field.AttachedAirbase;
            int count = t.Runway != null ? heights.Length : Math.Min(heights.Length, (int)(PadLook / Small) + 1);
            for (int i = 0; i < count; i++)
            {
                float a = i * Small, top = Mathf.Max(Near(a, 0f), Mathf.Max(Near(a, 50f), Near(a, -50f)));
                heights[i] = !ship && a < 150f ? 0f : top == float.MinValue ? -touch.y : top;
            }
            return count;
        }

        // Round the traffic pattern to the turn onto final.
        internal static void Weigh(Relief on, Circuit pattern, float a, float r, float above, float speed)
        {
            int count = pattern.Ahead(a, r, 300f, along, right);
            on.Weigh(along, right, count, 300f, above, on.Path(pattern.Offset + pattern.Stagger + pattern.Zone), speed * 15f, false);
        }

        private static void Frame(Vector3 at, Vector3 course)
        {
            touch = at.ToGlobalPosition();
            inbound = course;
            side = Vector3.Cross(Vector3.up, course);
        }

        private static float Top(float a, float r)
        {
            return Ask(big, bigAsked, Big, a, r);
        }

        private static float Near(float a, float r)
        {
            float top = Ask(small, smallAsked, Small, a, r);
            return float.IsNaN(top) ? float.MinValue : top;
        }

        private static float Ask(Dictionary<long, float> known, Queue<long> asked, float cell, float a, float r)
        {
            int i = Mathf.FloorToInt((touch.x - inbound.x * a + side.x * r) / cell), j = Mathf.FloorToInt((touch.z - inbound.z * a + side.z * r) / cell);
            long key = ((long)i << 32) | (uint)j;
            float top;
            if (known.TryGetValue(key, out top)) return top - touch.y;
            known[key] = float.NaN;
            asked.Enqueue(key);
            return float.NaN;
        }

        private static void Look(Dictionary<long, float> known, long key, float cell)
        {
            int i = (int)(key >> 32), j = (int)(uint)key;
            known[key] = Highest(new GlobalPosition((i + 0.5f) * cell, 0f, (j + 0.5f) * cell), cell * 0.5f, Quaternion.identity);
        }

        // One strip across the last kilometres to the runway, wider further out.
        private static void LookDown(int i)
        {
            float a = i * Slopes.Step;
            if (a <= threshold + 250f) return; // the airfield's own
            float wide = Relief.Beside(a), top = float.MinValue;
            int n = Mathf.CeilToInt(wide / 100f);
            Quaternion facing = Quaternion.LookRotation(inbound);
            for (int k = -n; k <= n; k++)
            {
                float r = k * wide / n;
                top = Mathf.Max(top, Highest(new GlobalPosition(touch.x - inbound.x * a + side.x * r, 0f, touch.z - inbound.z * a + side.z * r), 50f, facing));
            }
            slopes.Set(i, top - touch.y);
            if (i == slopes.Count - 1)
                Selector.Log.LogInfo(string.Format("{0} {1}: glide path {2:0.0} degrees from 3 km, {3:0.0} from 6 km, {4:0.0} from 12 km{5}. {6} looks at the ground, {7:0.00} ms each, {8:0.00} at most", Selector.FieldName, Selector.Current != null ? Selector.Current.Name : "",
                    slopes.Glide(3000f), slopes.Glide(6000f), slopes.Glide(12000f), slopes.Blocked(12000f) ? ", which is not enough" : "",
                    looks, looks > 0 ? spent * 1000.0 / Stopwatch.Frequency / looks : 0.0, slowest * 1000.0 / Stopwatch.Frequency));
        }

        // The first thing a flat box meets on its way down from above every mountain. The sea counts as ground.
        private static float Highest(GlobalPosition at, float half, Quaternion facing)
        {
            const float above = 6000f;
            Vector3 p = at.ToLocalPosition();
            float sea = Datum.LocalSeaY;
            p.y = sea + above;
            RaycastHit hit;
            return Physics.BoxCast(p, new Vector3(half, 0.5f, half), Vector3.down, out hit, facing, above, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore)
                ? Mathf.Max(0f, hit.point.y - sea) : 0f;
        }
    }
}

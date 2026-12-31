using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ShortFinal
{
    // Pointing at an airfield, runway, pad or ship on the full-size map shows the approach to it, and a click takes that one.
    // Off while linked with NO Map Overhaul, whose Runway tool does the same.
    internal static class MapPick
    {
        internal sealed class Choice
        {
            public Airbase Field;
            public Target Target;
            public bool Suitable;
        }

        // What counts as pointing at a runway: its strip and the last 5 km of its final approach; at a pad: a circle round it.
        // The widths are screen-size units (pixels at 1080p) either side, the same at any zoom, and more for a gamepad's
        // crosshair than for the mouse. Where several are within reach, the line the cursor is nearest to is meant.
        private const float Corridor = 5000f;  // metres
        private const float Reach = 32f, PadReach = 52f, Circle = 44f, PadCircle = 64f; // mouse, gamepad; then the same for landing pads
        private const float Close = 6f, Favour = 14f;
        private const float Margin = 8f, Slack = 6f; // how much nearer another must be to take over from the one shown, and how far that one reaches
        private const float Slip = 12f, Hold = 0.8f; // pixels and seconds that are still a click, and no dragging of the map

        internal static readonly List<Choice> Choices = new List<Choice>();
        internal static Choice Hover;
        internal static bool On { get; private set; }

        private static float refreshed;
        private static Target shown;     // what was shown in the last frame
        private static float[] over = new float[0], near = new float[0];
        private static Vector3 pressedAt;
        private static float pressedTime;
        private static bool taken; // another mod's panel or tool had the mouse in the last frame
        private static readonly List<RaycastResult> hits = new List<RaycastResult>();

        internal static void Update(Aircraft plane)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            bool on = plane != null && map != null && map.mapImage != null && DynamicMap.mapMaximized && Selector.ClickOnMap.Value && !MapLink.PicksRunways;
            shown = Hover != null ? Hover.Target : null;
            Hover = null;
            if (!on)
            {
                On = false;
                Choices.Clear();
                return;
            }
            if (!On || Time.unscaledTime - refreshed > 1f) Refresh(plane);
            On = true;

            // A tool that is done with its click lets go of the mouse at once, so the frame before counts too.
            bool free = !TacticalLink.TakesMouse, was = taken;
            taken = !free;
            if (Input.GetMouseButtonDown(0) && (!free || was)) pressedTime = float.MinValue;
            GlobalPosition cursor;
            if (!free || !map.TryGetCursorCoordinates(out cursor)) return;
            UnitMapIcon icon = IconUnderCursor();
            // Zoomed out, an airfield's own buildings cover its runways.
            // And our own things standing about there leave them to be clicked too, right on them.
            bool ours = icon != null && icon.unit != null && icon.unit.NetworkHQ == plane.NetworkHQ;
            Hover = icon == null || (ours && icon.unit is Building) ? Nearest(map, cursor, false) : OnShip(icon.unit);
            if (Hover == null && ours) Hover = Nearest(map, cursor, true);

            // A gamepad's button takes what is shown as soon as it goes down.
            if (free && Hover != null && PadLink.Pressed)
            {
                Take(Hover);
                return;
            }

            // The mouse button also drags the map, so only a press and release on the spot counts.
            if (Input.GetMouseButtonDown(0) && !was)
            {
                pressedAt = Input.mousePosition;
                pressedTime = Time.unscaledTime;
            }
            if (Hover == null || !Input.GetMouseButtonUp(0) || Time.unscaledTime - pressedTime > Hold
                || (Input.mousePosition - pressedAt).sqrMagnitude > Slip * Slip) return;
            Take(Hover);
        }

        private static void Take(Choice c)
        {
            Target t = c.Target;
            Selector.Select(c.Field, x => x.Runway == t.Runway && x.Reverse == t.Reverse && x.Pad == t.Pad);
        }

        // Best first within each field, as F6 has them.
        private static void Refresh(Aircraft plane)
        {
            refreshed = Time.unscaledTime;
            Choices.Clear();
            AircraftParameters p = plane.GetAircraftParameters();
            bool hook = plane.weaponManager.HasTailHook();
            foreach (Airbase a in Selector.Fields())
                foreach (Target t in Selector.TargetsFor(a, plane.transform.position))
                {
                    Choice c = new Choice();
                    c.Field = a;
                    c.Target = t;
                    c.Suitable = p.verticalLanding || t.Runway.Length >= p.takeoffDistance || (t.Runway.Arrestor && hook);
                    Choices.Add(c);
                }
        }

        // Units on the map keep their own clicks.
        private static UnitMapIcon IconUnderCursor()
        {
            if (EventSystem.current == null) return null;
            PointerEventData pointer = new PointerEventData(EventSystem.current);
            pointer.position = PadLink.Pointer; // the mouse, or a gamepad's crosshair
            hits.Clear();
            EventSystem.current.RaycastAll(pointer, hits);
            foreach (RaycastResult hit in hits)
            {
                UnitMapIcon icon = hit.gameObject.GetComponentInParent<UnitMapIcon>();
                if (icon != null) return icon;
            }
            return null;
        }

        // A ship's icon covers its deck, so the icon stands for the best way to land on it.
        private static Choice OnShip(Unit unit)
        {
            foreach (Choice c in Choices)
            {
                Unit ship;
                if (c.Field != null && c.Target.Alive && c.Field.TryGetAttachedUnit(out ship) && ship == unit) return c;
            }
            return null;
        }

        // How far out along the final approach pointing still means that runway, on the map as drawn.
        internal static float CorridorLength(float scale, float unit) { return Mathf.Max(Corridor * scale, 70f * unit); }

        // The way in that the cursor means, out of those it is close enough to. onIt: only right on a strip
        // or pad, not out along the approach, for where one of our own things has the click too.
        private static Choice Nearest(DynamicMap map, GlobalPosition cursor, bool onIt)
        {
            float scale = map.mapDisplayFactor, unit = MapMark.Unit(map);
            bool helicopter = Selector.Plane != null && Selector.Helicopter(Selector.Plane), pad = PadLink.Aiming;
            float reach = (onIt ? Close : pad ? PadReach : Reach) * unit, round = (onIt ? Close : pad ? PadCircle : Circle) * unit;
            Vector3 world = cursor.AsVector3();
            Vector2 at = new Vector2(world.x, world.z) * scale;
            if (over.Length < Choices.Count)
            {
                over = new float[Choices.Count];
                near = new float[Choices.Count];
            }
            int held = -1;
            for (int i = 0; i < Choices.Count; i++)
            {
                Target t = Choices[i].Target;
                over[i] = near[i] = float.MaxValue;
                if (!t.Alive) continue;
                if (!onIt && shown != null && shown.Runway == t.Runway && shown.Reverse == t.Reverse && shown.Pad == t.Pad) held = i;
                if (t.Runway != null)
                {
                    Vector2 start, end;
                    Ends(t, scale, unit, out start, out end);
                    // A strip too small on screen to tell its ends apart is all of it both ways, so the best end wins there.
                    bool whole = !t.Runway.Reversable || (end - start).magnitude < 40f * unit;
                    float ax, ay, bx, by;
                    Guidance.Corridor(start.x, start.y, end.x, end.y, onIt ? 0f : CorridorLength(scale, unit), whole, out ax, out ay, out bx, out by);
                    near[i] = Guidance.ToLine(at.x, at.y, ax, ay, bx, by);
                    over[i] = near[i] - HalfWidth(t, scale, unit) - reach;
                }
                else
                {
                    // No approach of its own: it is drawn from wherever you are, so only the pad itself counts.
                    near[i] = Mathf.Max(0f, (MapMark.OnMap(t.Pad.point.position, scale) - at).magnitude - HalfSize(t, scale, unit));
                    over[i] = near[i] - round;
                    // Pads lie beside runways and are small, and are what a helicopter is after.
                    if (helicopter) near[i] -= Favour * unit;
                }
            }
            int found = Guidance.Pointed(over, near, Choices.Count, held, Slack * unit, Margin * unit, 0.5f * unit);
            return found < 0 ? null : Choices[found];
        }

        // As drawn: never too small to see.
        internal static float HalfWidth(Target t, float scale, float unit) { return Mathf.Max(t.Runway.GetWidth() * scale * 0.5f, 4f * unit); }
        internal static float HalfSize(Target t, float scale, float unit) { return Mathf.Max(t.Pad.size * 0.5f * scale, 5f * unit); }

        internal static void Ends(Target t, float scale, float unit, out Vector2 start, out Vector2 end)
        {
            Airbase.Runway.RunwayUsage use = new Airbase.Runway.RunwayUsage(t.Runway, t.Reverse);
            start = MapMark.OnMap(use.GetStart().position, scale);
            end = MapMark.OnMap(use.GetEnd().position, scale);
            float longer = 30f * unit / Mathf.Max(0.001f * unit, (end - start).magnitude);
            if (longer <= 1f) return;
            Vector2 middle = (start + end) * 0.5f, half = (end - start) * (0.5f * longer);
            start = middle - half;
            end = middle + half;
        }
    }
}

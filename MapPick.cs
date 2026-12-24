using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ShortFinal
{
    // Clicking a runway end, pad or ship on the full-size map to land there.
    // Off while linked with NO Map Overhaul, whose Runway tool does the same.
    internal static class MapPick
    {
        internal sealed class Choice
        {
            public Airbase Field;
            public Target Target;
            public bool Suitable;
        }

        private const float Reach = 12f; // screen-size units from the cursor

        internal static readonly List<Choice> Choices = new List<Choice>();
        internal static Choice Hover;
        internal static bool On { get; private set; }

        private static float refreshed;
        private static Vector3 pressedAt;
        private static float pressedTime;
        private static bool taken; // another mod's panel or tool had the mouse in the last frame
        private static readonly List<RaycastResult> hits = new List<RaycastResult>();

        internal static void Update(Aircraft plane)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            bool on = plane != null && map != null && map.mapImage != null && DynamicMap.mapMaximized && Selector.ClickOnMap.Value && !MapLink.PicksRunways;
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
            bool clear = icon == null || (icon.unit is Building && icon.unit.NetworkHQ == plane.NetworkHQ);
            Hover = clear ? Nearest(map, cursor) : OnShip(icon.unit);

            // The same button drags the map, so only a press and release on the spot counts.
            if (Input.GetMouseButtonDown(0) && !was)
            {
                pressedAt = Input.mousePosition;
                pressedTime = Time.unscaledTime;
            }
            if (Hover == null || !Input.GetMouseButtonUp(0) || Time.unscaledTime - pressedTime > 0.5f
                || (Input.mousePosition - pressedAt).sqrMagnitude > 36f) return;
            Target t = Hover.Target;
            Selector.Select(Hover.Field, x => x.Runway == t.Runway && x.Reverse == t.Reverse && x.Pad == t.Pad);
        }

        // Best first within each field, as F6 has them. Pads only for aircraft that can use them.
        private static void Refresh(Aircraft plane)
        {
            refreshed = Time.unscaledTime;
            Choices.Clear();
            AircraftParameters p = plane.GetAircraftParameters();
            bool hook = plane.weaponManager.HasTailHook();
            foreach (Airbase a in Selector.Fields())
                foreach (Target t in Selector.TargetsFor(a, plane.transform.position))
                {
                    if (t.Runway == null && !p.verticalLanding) continue;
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
            pointer.position = Input.mousePosition;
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

        private static Choice Nearest(DynamicMap map, GlobalPosition cursor)
        {
            float scale = map.mapDisplayFactor, unit = MapMark.Unit(map), best = Reach * unit;
            Vector3 world = cursor.AsVector3();
            Vector2 at = new Vector2(world.x, world.z) * scale;
            Choice found = null;
            foreach (Choice c in Choices)
            {
                if (!c.Target.Alive) continue;
                float far;
                if (c.Target.Runway != null)
                {
                    // Each half of the strip belongs to the end you would land over. Too small to tell apart, the first and best wins.
                    Vector2 start, end;
                    Ends(c.Target, scale, out start, out end);
                    Vector2 to = (end - start).magnitude < 30f * unit ? end : (start + end) * 0.5f;
                    far = Guidance.ToLine(at.x, at.y, start.x, start.y, to.x, to.y);
                }
                else far = (MapMark.OnMap(c.Target.Pad.point.position, scale) - at).magnitude;
                if (far >= best - 0.01f * unit) continue;
                best = far;
                found = c;
            }
            return found;
        }

        internal static void Ends(Target t, float scale, out Vector2 start, out Vector2 end)
        {
            Airbase.Runway.RunwayUsage use = new Airbase.Runway.RunwayUsage(t.Runway, t.Reverse);
            start = MapMark.OnMap(use.GetStart().position, scale);
            end = MapMark.OnMap(use.GetEnd().position, scale);
        }
    }
}

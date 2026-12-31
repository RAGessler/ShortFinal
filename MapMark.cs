using System.Collections.Generic;
using NuclearOption.UIStyleSystem;
using UnityEngine;
using UnityEngine.UI;

namespace ShortFinal
{
    // The selected runway or pad on the map and minimap: the outlined strip, its number at the
    // landing end, and a dashed approach with a tick every km or mile and arrows the way you land.
    // NO Map Overhaul's own drawings take its place when that mod is showing the same runway.
    internal static class MapMark
    {
        private static GameObject root;
        private static Transform strokes; // under the text
        private static GameObject over;   // the preview of what a click would take, over the unit icons that would hide it
        private static Transform preview;
        private static Text label, number, hint;
        // Those of the selected one, and those of the preview.
        private static readonly List<RectTransform>[] bars = { new List<RectTransform>(), new List<RectTransform>() };
        private static readonly int[] used = new int[2];
        private static int layer;
        private static float pixel; // one screen-size unit, whatever the map zoom
        private static Color colour;

        internal static void Remove()
        {
            if (root != null) Object.Destroy(root);
            if (over != null) Object.Destroy(over);
            root = over = null;
            strokes = preview = null;
            label = number = hint = null;
            foreach (List<RectTransform> all in bars) all.Clear();
        }

        internal static void Draw(Aircraft plane, Target t)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            bool usable = plane != null && map != null && map.mapImage != null && map.iconLayer != null;
            bool show = usable && t != null && t.Alive && !MapLink.DrawsMap
                && (DynamicMap.mapMaximized ? Selector.ShowOnMap : Selector.ShowOnMinimap).Value;
            MapPick.Choice hover = usable && MapPick.On ? MapPick.Hover : null;
            bool pick = hover != null && hover.Target.Alive && !(show && Same(hover.Target, t));
            if (over != null && over.activeSelf && !pick) over.SetActive(false); // beside root, not in it
            if (!show && !pick)
            {
                if (root != null && root.activeSelf) root.SetActive(false);
                return;
            }
            if (root == null || over == null) Build(map);
            if (!root.activeSelf) root.SetActive(true);

            used[0] = used[1] = 0;
            pixel = Unit(map);
            hint.enabled = false;
            if (pick)
            {
                if (!over.activeSelf) over.SetActive(true);
                if (over.transform.GetSiblingIndex() != over.transform.parent.childCount - 1) over.transform.SetAsLastSibling(); // new icons come on top
                layer = 1;
                DrawPreview(map, plane, hover);
                layer = 0;
            }
            if (show) DrawTarget(map, plane, t);
            else label.enabled = number.enabled = false;
            for (int n = 0; n < 2; n++)
                for (int i = used[n]; i < bars[n].Count; i++) if (bars[n][i].gameObject.activeSelf) bars[n][i].gameObject.SetActive(false);
        }

        internal static float Unit(DynamicMap map)
        {
            return (DynamicMap.mapMaximized ? 1f : 0.7f) / Mathf.Max(0.0001f, map.mapImage.transform.localScale.x);
        }

        // The approach that a click would take, drawn only while the cursor is by it, and lighter than
        // the selected one: a thin dashed line in from the end you would land over.
        private static void DrawPreview(DynamicMap map, Aircraft plane, MapPick.Choice c)
        {
            Target t = c.Target;
            float scale = map.mapDisplayFactor;
            string deck = LandingHud.Deck(plane, t);
            colour = ThemeManager.Active.ColorTheme.MapIconFriendlySelected;
            colour.a = c.Suitable ? 0.85f : 0.55f;

            Vector2 touch, inbound;
            if (t.Runway != null)
            {
                Vector2 end;
                MapPick.Ends(t, scale, pixel, out touch, out end);
                inbound = (end - touch).normalized;
                Color line = colour;
                colour.a = 0.3f; // which strip, without covering what is on it
                Bar(touch, end, MapPick.HalfWidth(t, scale, pixel) * 2f);
                colour = line;
            }
            else
            {
                touch = OnMap(t.Pad.point.position, scale);
                inbound = (touch - OnMap(plane.transform.position, scale)).normalized;
                Bar(touch - new Vector2(3f * pixel, 0f), touch + new Vector2(3f * pixel, 0f), 6f * pixel);
            }
            // For a runway, as far out as it can be pointed at.
            float length = t.Runway != null ? MapPick.CorridorLength(scale, pixel) : ApproachLength(plane, t, scale);
            if (length / pixel < 100f) Edged(touch - inbound * length, touch, 1.5f * pixel);
            else Dashes(touch, inbound, length);
            Arrow(touch - inbound * (length * 0.4f), inbound);

            // Named at the touchdown end, clear of the line.
            bool below = inbound.y < -0.3f;
            hint.enabled = true;
            hint.text = Selector.NameOf(c.Field) + "  " + t.Name + (!string.IsNullOrEmpty(deck) ? "  " + deck : c.Suitable || deck != null ? "" : "  SHORT FIELD");
            hint.color = Color.white;
            hint.rectTransform.pivot = new Vector2(0.5f, below ? 1f : 0f);
            hint.alignment = below ? TextAnchor.UpperCenter : TextAnchor.LowerCenter;
            hint.rectTransform.localPosition = touch + new Vector2(0f, (below ? -14f : 14f) * pixel);
            hint.rectTransform.localScale = Vector3.one * pixel;
        }

        private static float ApproachLength(Aircraft plane, Target t, float scale)
        {
            return Mathf.Max((t.Runway != null ? LandingHud.LineUpDistance(plane) : Selector.FixDistance.Value) * scale, 70f * pixel);
        }

        // Evenly spaced dashes, however long the line is on screen.
        private static void Dashes(Vector2 touch, Vector2 inbound, float length)
        {
            int dashes = Mathf.Clamp(Mathf.RoundToInt(length / pixel / 11f), 4, 40);
            float step = length / dashes;
            for (int i = 0; i < dashes; i++)
                Edged(touch - inbound * (step * (i + 0.95f)), touch - inbound * (step * (i + 0.35f)), 1.5f * pixel);
        }

        private static void Arrow(Vector2 tip, Vector2 inbound)
        {
            Vector2 back = tip - inbound * (7f * pixel), side = new Vector2(-inbound.y, inbound.x) * (5f * pixel);
            Edged(tip, back + side, 1.5f * pixel);
            Edged(tip, back - side, 1.5f * pixel);
        }

        // The very one already drawn as selected needs no preview. The other end of its runway does.
        private static bool Same(Target a, Target b)
        {
            return a.Runway != null ? a.Runway == b.Runway && a.Reverse == b.Reverse : a.Pad == b.Pad;
        }

        private static void Square(Vector2 at, float half, float width)
        {
            Vector2 x = new Vector2(half, 0f), y = new Vector2(0f, half);
            Bar(at - x - y, at + x - y, width);
            Bar(at + x - y, at + x + y, width);
            Bar(at + x + y, at - x + y, width);
            Bar(at - x + y, at - x - y, width);
        }

        private static void DrawTarget(DynamicMap map, Aircraft plane, Target t)
        {
            colour = ThemeManager.Active.ColorTheme.MapIconFriendlySelected;
            float scale = map.mapDisplayFactor;

            Vector2 touch, inbound;
            number.enabled = t.Runway != null;
            if (t.Runway != null)
            {
                Airbase.Runway.RunwayUsage use = new Airbase.Runway.RunwayUsage(t.Runway, t.Reverse);
                touch = OnMap(use.GetStart().position, scale); // the line starts at the runway's edge, not inside it
                inbound = Flat(use.GetDirection()).normalized;
                Vector2 end = OnMap(use.GetEnd().position, scale);
                float wide = Mathf.Max(t.Runway.GetWidth() * scale, 4f * pixel);
                Color line = colour;
                Bar(touch - inbound * pixel, end + inbound * pixel, wide + 2f * pixel);
                colour = Color.black;
                Bar(touch, end, wide);
                colour = line;

                number.text = t.Name.Replace("RWY ", "");
                number.color = Color.white;
                number.rectTransform.localPosition = touch + new Vector2(inbound.y, -inbound.x) * (wide * 0.5f + 13f * pixel);
                number.rectTransform.localScale = Vector3.one * pixel;
                number.rectTransform.rotation = Quaternion.identity; // upright on the turning minimap
            }
            else
            {
                // A pad has no set direction, so show the way in from where you are.
                touch = OnMap(t.Pad.point.position, scale);
                inbound = (touch - OnMap(plane.transform.position, scale)).normalized;
                Square(touch, Mathf.Max(t.Pad.size * 0.5f * scale, 6f * pixel), 2f * pixel);
            }

            float length = ApproachLength(plane, t, scale);
            Vector2 side = new Vector2(-inbound.y, inbound.x);
            // Zoomed out, the marks on the line would run into each other, so the shorter it gets the fewer it has:
            // first the distance ticks go, then the second arrow, and last the dashes join up.
            float room = length / pixel;
            if (room < 100f) Edged(touch - inbound * length, touch, 1.5f * pixel);
            if (room >= 100f) Dashes(touch, inbound, length);

            float unit = TacticalLink.Mark(PlayerSettings.unitSystem == PlayerSettings.UnitSystem.Metric ? 1000f : 1852f) * scale;
            if (unit > 40f * pixel)
                for (float d = unit; d <= length + 0.01f * unit; d += unit)
                    Edged(touch - inbound * d - side * (4f * pixel), touch - inbound * d + side * (4f * pixel), 1.5f * pixel);
            int arrows = room < 200f ? 1 : 2;
            for (int i = 1; i <= arrows; i++)
                Arrow(touch - inbound * (length * (arrows == 1 ? 0.45f : i * 0.5f - 0.2f)), inbound);
            // The minimap is small and turns with the aircraft, and the HUD already says all this.
            label.enabled = DynamicMap.mapMaximized;
            if (!label.enabled) return;
            int course = Mathf.RoundToInt(Guidance.Bearing(inbound.x, inbound.y)) % 360;
            label.text = Selector.FieldName + "\n" + t.Name + (t.Runway != null ? "  CRS " + (course == 0 ? 360 : course).ToString("000") : "");
            label.color = colour;
            // Beyond the far end of the approach line, on the side facing away from the field.
            label.rectTransform.pivot = new Vector2(inbound.x > 0f ? 1f : 0f, 0.5f);
            label.alignment = inbound.x > 0f ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            label.rectTransform.localPosition = touch - inbound * (length + 12f * pixel);
            label.rectTransform.localScale = Vector3.one * pixel;
        }

        private static Vector2 Flat(Vector3 v)
        {
            return new Vector2(v.x, v.z);
        }

        internal static Vector2 OnMap(Vector3 world, float scale)
        {
            return Flat(world.ToGlobalPosition().AsVector3()) * scale;
        }

        // A dark rim keeps thin lines readable over the map's own green ones.
        private static void Edged(Vector2 a, Vector2 b, float width)
        {
            Color line = colour;
            Vector2 cap = (b - a).normalized * pixel;
            colour = new Color(0f, 0f, 0f, 0.8f * line.a);
            Bar(a - cap, b + cap, width + 2f * pixel);
            colour = line;
            Bar(a, b, width);
        }

        private static void Bar(Vector2 a, Vector2 b, float width)
        {
            List<RectTransform> own = bars[layer];
            if (used[layer] == own.Count)
            {
                GameObject go = new GameObject("Bar", typeof(RectTransform));
                go.transform.SetParent(layer == 0 ? strokes : preview, false);
                go.AddComponent<Image>().raycastTarget = false; // never in the way of map clicks
                own.Add((RectTransform)go.transform);
            }
            RectTransform r = own[used[layer]++];
            if (!r.gameObject.activeSelf) r.gameObject.SetActive(true);
            Vector2 d = b - a;
            r.localPosition = (a + b) * 0.5f;
            r.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            r.sizeDelta = new Vector2(d.magnitude, width);
            r.GetComponent<Image>().color = colour;
        }

        private static void Build(DynamicMap map)
        {
            Remove();
            root = new GameObject("ShortFinalMapMark", typeof(RectTransform));
            root.transform.SetParent(map.iconLayer.transform, false);
            root.transform.localPosition = Vector3.zero; // the map's origin is the world's
            root.transform.SetAsFirstSibling(); // under the unit icons
            strokes = new GameObject("Strokes", typeof(RectTransform)).transform;
            strokes.SetParent(root.transform, false);
            over = new GameObject("ShortFinalMapPick", typeof(RectTransform));
            over.transform.SetParent(map.iconLayer.transform, false);
            over.transform.localPosition = Vector3.zero;
            preview = new GameObject("Strokes", typeof(RectTransform)).transform;
            preview.SetParent(over.transform, false);

            Text sample = map.GetComponentInChildren<Text>(true);
            Font font = sample != null && sample.font != null ? sample.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label = NewText("Label", font, 16);
            number = NewText("Number", font, 13);
            number.alignment = TextAnchor.MiddleCenter;
            hint = NewText("Hint", font, 16);
            hint.transform.SetParent(over.transform, false);
        }

        private static Text NewText(string name, Font font, int size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(root.transform, false);
            Text text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            go.AddComponent<Outline>().effectColor = Color.black;
            return text;
        }
    }
}

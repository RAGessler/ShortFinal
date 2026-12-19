using System.Collections.Generic;
using NuclearOption.UIStyleSystem;
using UnityEngine;
using UnityEngine.UI;

namespace ShortFinal
{
    // The selected runway or pad on the map and minimap: the landing strip, the approach
    // to it, and arrows pointing the way you land.
    internal static class MapMark
    {
        private static GameObject root;
        private static Text label;
        private static readonly List<RectTransform> bars = new List<RectTransform>();
        private static int used;
        private static float pixel; // one screen-size unit, whatever the map zoom
        private static Color colour;

        internal static void Remove()
        {
            if (root != null) Object.Destroy(root);
            root = null;
            label = null;
            bars.Clear();
        }

        internal static void Draw(Aircraft plane, Target t)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            bool show = t != null && t.Alive && plane != null && map != null && map.mapImage != null
                && (DynamicMap.mapMaximized ? Selector.ShowOnMap : Selector.ShowOnMinimap).Value;
            if (!show)
            {
                if (root != null && root.activeSelf) root.SetActive(false);
                return;
            }
            if (root == null) Build(map);
            if (!root.activeSelf) root.SetActive(true);
            root.transform.SetAsLastSibling();

            used = 0;
            pixel = (DynamicMap.mapMaximized ? 1f : 0.7f) / Mathf.Max(0.0001f, map.mapImage.transform.localScale.x);
            colour = ThemeManager.Active.ColorTheme.MapIconFriendlySelected;
            float scale = map.mapDisplayFactor;

            Vector2 touch, inbound;
            if (t.Runway != null)
            {
                Airbase.Runway.RunwayUsage use = new Airbase.Runway.RunwayUsage(t.Runway, t.Reverse);
                touch = Flat(use.GetTouchdownPoint().AsVector3()) * scale;
                inbound = Flat(use.GetDirection()).normalized;
                Bar(OnMap(t.Runway.Start.position, scale), OnMap(t.Runway.End.position, scale),
                    Mathf.Max(t.Runway.GetWidth() * scale, 5f * pixel));
            }
            else
            {
                // A pad has no set direction, so show the way in from where you are.
                touch = OnMap(t.Pad.point.position, scale);
                inbound = (touch - OnMap(plane.transform.position, scale)).normalized;
                float half = Mathf.Max(t.Pad.size * 0.5f * scale, 6f * pixel);
                Vector2 x = new Vector2(half, 0f), y = new Vector2(0f, half);
                Bar(touch - x - y, touch + x - y, 2f * pixel);
                Bar(touch + x - y, touch + x + y, 2f * pixel);
                Bar(touch + x + y, touch - x + y, 2f * pixel);
                Bar(touch - x + y, touch - x - y, 2f * pixel);
            }

            float length = Mathf.Max(Selector.FixDistance.Value * scale, 70f * pixel);
            Vector2 side = new Vector2(-inbound.y, inbound.x) * (6f * pixel);
            Bar(touch - inbound * length, touch, 2f * pixel);
            for (int i = 1; i <= 3; i++)
            {
                Vector2 tip = touch - inbound * (length * (i * 0.3f - 0.1f)), back = tip - inbound * (9f * pixel);
                Bar(tip, back + side, 2.5f * pixel);
                Bar(tip, back - side, 2.5f * pixel);
            }
            for (int i = used; i < bars.Count; i++) bars[i].gameObject.SetActive(false);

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

        private static Vector2 OnMap(Vector3 world, float scale)
        {
            return Flat(world.ToGlobalPosition().AsVector3()) * scale;
        }

        private static void Bar(Vector2 a, Vector2 b, float width)
        {
            if (used == bars.Count)
            {
                GameObject go = new GameObject("Bar", typeof(RectTransform));
                go.transform.SetParent(root.transform, false);
                go.AddComponent<Image>().raycastTarget = false; // never in the way of map clicks
                bars.Add((RectTransform)go.transform);
            }
            RectTransform r = bars[used++];
            r.gameObject.SetActive(true);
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
            root.transform.SetParent(map.mapImage.transform, false);
            root.transform.localPosition = Vector3.zero; // the map's origin is the world's

            Text sample = map.GetComponentInChildren<Text>(true);
            GameObject go = new GameObject("Label", typeof(RectTransform));
            go.transform.SetParent(root.transform, false);
            label = go.AddComponent<Text>();
            label.font = sample != null && sample.font != null ? sample.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 16;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            go.AddComponent<Outline>().effectColor = Color.black;
        }
    }
}

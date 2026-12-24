using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShortFinal
{
    // A page of our own on the game's buttons beside the full-size map. It has twelve and pages for six; the others are
    // all there, only without a page to open. Looks are taken from the game's own pages.
    internal static class NativePanel
    {
        private static readonly FieldInfo LeftButtons = LandingHud.Find(typeof(VirtualMFD), "leftButtons");
        private static readonly FieldInfo RightButtons = LandingHud.Find(typeof(VirtualMFD), "rightButtons");
        private static readonly FieldInfo LeftScreens = LandingHud.Find(typeof(VirtualMFD), "leftScreens");
        private static readonly FieldInfo RightScreens = LandingHud.Find(typeof(VirtualMFD), "rightScreens");

        private static VirtualMFD tried; // there is one per mission
        private static float nextLook;
        private static TextMeshProUGUI sample; // the label of one of the game's buttons
        private static Sprite frame;

        // With the map open, until there is a page. Does nothing when another mod has taken the last free button.
        internal static void Install(string label, Action<MFDScreen> build)
        {
            if (tried != null || Time.unscaledTime < nextLook) return;
            nextLook = Time.unscaledTime + 0.5f;
            VirtualMFD mfd = UnityEngine.Object.FindFirstObjectByType<VirtualMFD>();
            if (mfd == null) return;
            tried = mfd;
            if (Add(mfd, label, build, (List<Button>)LeftButtons.GetValue(mfd), (List<MFDScreen>)LeftScreens.GetValue(mfd), Vector3.left)
                || Add(mfd, label, build, (List<Button>)RightButtons.GetValue(mfd), (List<MFDScreen>)RightScreens.GetValue(mfd), Vector3.right)) return;
            Selector.Log.LogWarning("No free button beside the map for the landing page");
        }

        private static bool Add(VirtualMFD mfd, string label, Action<MFDScreen> build, List<Button> buttons, List<MFDScreen> screens, Vector3 away)
        {
            // One of the game's full-size pages to go by: the first on each side changes its size with what is in it.
            MFDScreen like = screens.Find(s => s != null && s.displayPanel != null && s.displayPanel.GetComponent<Image>() != null && ((RectTransform)s.transform).rect.height > 100f);
            int slot = -1;
            for (int i = 0; i < buttons.Count && slot < 0; i++) if (buttons[i] != null && (i >= screens.Count || screens[i] == null)) slot = i;
            if (like == null || slot < 0) return false;
            Button button = buttons[slot];
            TextMeshProUGUI text = button.GetComponentInChildren<TextMeshProUGUI>(true);
            Image light = null;
            foreach (Image i in button.GetComponentsInChildren<Image>(true)) if (i.name == like.highlight.name) light = i;
            if (text == null || light == null) return false;
            sample = text;

            GameObject root = new GameObject("ShortFinalPage", typeof(RectTransform));
            root.SetActive(false);
            root.layer = like.gameObject.layer;
            root.transform.SetParent(like.transform.parent, false);
            Copy((RectTransform)like.transform, (RectTransform)root.transform);
            GameObject panel = new GameObject("DisplayPanel", typeof(RectTransform));
            panel.layer = root.layer;
            panel.transform.SetParent(root.transform, false);
            Copy((RectTransform)like.displayPanel.transform, (RectTransform)panel.transform);
            Image back = panel.AddComponent<Image>(), model = like.displayPanel.GetComponent<Image>();
            back.sprite = model.sprite;
            back.type = model.type;
            back.color = model.color;
            back.material = model.material;

            MFDScreen screen = root.AddComponent<MFDScreen>();
            screen.displayPanel = panel;
            screen.label = text;
            screen.highlight = light;
            screen.aircraftOnly = true;
            root.SetActive(true);
            build(screen);

            while (screens.Count <= slot) screens.Add(null);
            screens[slot] = screen;
            screen.Setup(mfd, label);
            screen.CloseScreen(Screen.width * away);
            button.enabled = true; // the game switches off those without a page
            Selector.Log.LogInfo("Landing page added beside the map, button " + (slot + 1) + (away.x < 0f ? " left" : " right"));
            return true;
        }

        private static void Copy(RectTransform from, RectTransform to)
        {
            to.anchorMin = from.anchorMin;
            to.anchorMax = from.anchorMax;
            to.pivot = from.pivot;
            to.sizeDelta = from.sizeDelta;
            to.anchoredPosition = from.anchoredPosition;
            to.localScale = from.localScale;
        }

        internal static TextMeshProUGUI Label(Transform parent, string text, float size, FontStyles look, TextAlignmentOptions side)
        {
            GameObject go = new GameObject("Text", typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
            t.font = sample.font;
            t.fontSharedMaterial = sample.fontSharedMaterial;
            t.fontSize = size;
            t.fontStyle = look;
            t.alignment = side;
            t.color = sample.color;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.text = text;
            return t;
        }

        internal static Button Button(Transform parent, string name, out Image edge, out TextMeshProUGUI text)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            Image fill = go.AddComponent<Image>();
            fill.color = new Color(0.06f, 0.11f, 0.12f, 0.8f); // as the game's buttons beside the map
            Button b = go.AddComponent<Button>();
            b.targetGraphic = fill;
            ColorBlock colours = b.colors;
            colours.highlightedColor = new Color(1f, 1f, 1f, 0.6f);
            colours.pressedColor = new Color(1f, 1f, 1f, 0.3f);
            b.colors = colours;

            GameObject border = new GameObject("Border", typeof(RectTransform));
            border.layer = go.layer;
            border.transform.SetParent(go.transform, false);
            edge = border.AddComponent<Image>();
            edge.sprite = Frame;
            edge.type = Image.Type.Sliced;
            edge.raycastTarget = false;
            Fill(edge.rectTransform, 0f);

            text = Label(go.transform, "", 12f, FontStyles.Normal, TextAlignmentOptions.Center);
            Fill(text.rectTransform, 4f);
            return b;
        }

        private static void Fill(RectTransform r, float margin)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(margin, 0f);
            r.offsetMax = new Vector2(-margin, 0f);
        }

        // A hollow box whose lines keep their width at any size.
        private static Sprite Frame
        {
            get
            {
                if (frame != null) return frame;
                const int size = 16, line = 2;
                Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
                t.hideFlags = HideFlags.HideAndDontSave;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        t.SetPixel(x, y, x < line || y < line || x >= size - line || y >= size - line ? Color.white : Color.clear);
                t.Apply();
                frame = Sprite.Create(t, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 130f, 0, SpriteMeshType.FullRect, new Vector4(4f, 4f, 4f, 4f));
                frame.hideFlags = HideFlags.HideAndDontSave;
                return frame;
            }
        }
    }
}

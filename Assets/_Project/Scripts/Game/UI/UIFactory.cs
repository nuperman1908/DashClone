using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DashClone.Game
{
    /// <summary>Tạo phần tử uGUI bằng code, dùng font hệ thống có sẵn của Unity.</summary>
    public sealed class UIFactory
    {
        public readonly Font Font;
        public readonly Sprite Sprite;

        public static readonly Color PanelColor = new Color(0f, 0f, 0f, 0.72f);
        public static readonly Color ButtonColor = new Color(0.08f, 0.1f, 0.16f, 0.82f);
        public static readonly Color ButtonHover = new Color(1f, 1f, 1f, 0.25f);
        public static readonly Color Accent = new Color(0.49f, 1f, 0.31f, 1f);

        public UIFactory(Sprite white)
        {
            Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Sprite = white;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        public static RectTransform Stretch(RectTransform rt, float pad = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(pad, pad);
            rt.offsetMax = new Vector2(-pad, -pad);
            return rt;
        }

        public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public Image Panel(string name, Transform parent, Color color)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Sprite;
            img.color = color;
            return img;
        }

        public Text Label(Transform parent, string text, int size, TextAnchor align = TextAnchor.MiddleCenter, Color? color = null)
        {
            var rt = Rect("Text", parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.alignment = align;
            t.color = color ?? Color.white;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        public Button Button(Transform parent, string label, UnityAction onClick, int fontSize = 34, float height = 84f)
        {
            var img = Panel("Button: " + label, parent, ButtonColor);
            var btn = img.gameObject.AddComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(2.2f, 2.2f, 2.6f, 1f);
            colors.pressedColor = new Color(0.6f, 0.6f, 0.6f, 1f);
            colors.selectedColor = new Color(1.6f, 1.6f, 1.9f, 1f);
            colors.colorMultiplier = 2.5f;
            btn.colors = colors;
            btn.targetGraphic = img;
            if (onClick != null) btn.onClick.AddListener(onClick);
            var le = img.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            var text = Label(img.transform, label, fontSize);
            Stretch(text.rectTransform, 8f);
            return btn;
        }

        public static void SetButtonLabel(Button b, string label) => b.GetComponentInChildren<Text>().text = label;

        public static readonly Color FieldColor = new Color(1f, 1f, 1f, 0.1f);

        /// <summary>Ô nhập một dòng. <paramref name="onEnd"/> chạy khi rời ô hoặc bấm Enter.</summary>
        public InputField Input(Transform parent, string value, UnityAction<string> onEnd, InputField.ContentType type = InputField.ContentType.Standard,
            int fontSize = 24, float height = 56f, string placeholder = "")
        {
            var bg = Panel("Input", parent, FieldColor);
            var le = bg.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            var text = Label(bg.transform, "", fontSize, TextAnchor.MiddleLeft);
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            Stretch(text.rectTransform, 10f);
            var ph = Label(bg.transform, placeholder, fontSize, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.35f));
            Stretch(ph.rectTransform, 10f);
            var f = bg.gameObject.AddComponent<InputField>();
            f.textComponent = text;
            f.placeholder = ph;
            f.targetGraphic = bg;
            f.contentType = type;
            f.lineType = InputField.LineType.SingleLine;
            f.text = value ?? "";
            if (onEnd != null) f.onEndEdit.AddListener(onEnd);
            return f;
        }

        /// <summary>Vùng cuộn dọc lấp đầy <paramref name="parent"/>; trả về content (cột) để thêm phần tử.</summary>
        public RectTransform ScrollArea(Transform parent, float spacing, int padding = 0)
        {
            var view = Rect("Scroll", parent);
            Stretch(view);
            var hit = view.gameObject.AddComponent<Image>();
            hit.sprite = Sprite;
            hit.color = new Color(0f, 0f, 0f, 0.002f);
            view.gameObject.AddComponent<RectMask2D>();

            var content = Rect("Content", view);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = content.offsetMax = Vector2.zero;
            Column(content, spacing, padding);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = view;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            return content;
        }

        /// <summary>Hàng ngang tự xếp phần tử con, cao cố định.</summary>
        public RectTransform Row(Transform parent, float height, float spacing = 8f, bool expand = true)
        {
            var row = Rect("Row", parent);
            var le = row.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = expand;
            h.childForceExpandHeight = true;
            return row;
        }

        /// <summary>Đặt độ rộng ưu tiên (và tối thiểu) cho phần tử trong layout.</summary>
        public static T Width<T>(T c, float width, float flexible = 0f) where T : Component
        {
            var le = c.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width;
            le.flexibleWidth = flexible;
            return c;
        }

        /// <summary>Danh sách cuộn dọc cao cố định; trả về content để thêm hàng vào.</summary>
        public RectTransform ScrollList(Transform parent, float height, float spacing)
        {
            var view = Rect("Scroll", parent);
            view.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            var hit = view.gameObject.AddComponent<Image>();
            hit.sprite = Sprite;
            hit.color = new Color(0f, 0f, 0f, 0.002f);
            view.gameObject.AddComponent<RectMask2D>();

            var content = Rect("Content", view);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = content.offsetMax = Vector2.zero;
            Column(content, spacing);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = view;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 60f;
            return content;
        }

        public VerticalLayoutGroup Column(RectTransform rt, float spacing, int padding = 0)
        {
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = new RectOffset(padding, padding, padding, padding);
            v.childAlignment = TextAnchor.UpperCenter;
            v.childControlHeight = true;
            v.childControlWidth = true;
            v.childForceExpandHeight = false;
            v.childForceExpandWidth = true;
            return v;
        }

        public Slider Slider(Transform parent, string label, float min, float max, float value, Action<float, Text> onChange, bool whole = false)
        {
            var row = Rect("Slider: " + label, parent);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 80f;
            var title = Label(row, label, 28, TextAnchor.MiddleLeft);
            title.rectTransform.anchorMin = new Vector2(0f, 0f);
            title.rectTransform.anchorMax = new Vector2(0.42f, 1f);
            title.rectTransform.offsetMin = title.rectTransform.offsetMax = Vector2.zero;

            var valueText = Label(row, "", 28, TextAnchor.MiddleRight);
            valueText.rectTransform.anchorMin = new Vector2(0.84f, 0f);
            valueText.rectTransform.anchorMax = new Vector2(1f, 1f);
            valueText.rectTransform.offsetMin = valueText.rectTransform.offsetMax = Vector2.zero;

            var area = Rect("Track", row);
            area.anchorMin = new Vector2(0.44f, 0.35f);
            area.anchorMax = new Vector2(0.82f, 0.65f);
            area.offsetMin = area.offsetMax = Vector2.zero;
            var bg = area.gameObject.AddComponent<Image>();
            bg.sprite = Sprite;
            bg.color = new Color(1f, 1f, 1f, 0.15f);

            var fillArea = Rect("Fill Area", area);
            Stretch(fillArea);
            var fill = Panel("Fill", fillArea, Accent);
            Stretch(fill.rectTransform);

            var handleArea = Rect("Handle Area", area);
            Stretch(handleArea);
            var handle = Panel("Handle", handleArea, Color.white);
            handle.rectTransform.sizeDelta = new Vector2(28f, 0f);

            var slider = area.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = whole;
            slider.value = value;
            slider.onValueChanged.AddListener(v => onChange(v, valueText));
            onChange(value, valueText);
            return slider;
        }
    }
}

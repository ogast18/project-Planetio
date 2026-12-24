using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Small helpers for UI built in code (used by the menu). Layout is done with anchors for the big regions
// and layout groups for lists, so nothing has to be measured by hand. Everything here runs on actions only, never per frame.
// Look: a calm holographic display. Dark glass panels, thin light lines, soft colours, nothing bright.
public static class UIKit
{
    // Palette. Names kept from the old UI: Green = success, Blue = holo cyan (selected / actionable),
    // Grey = secondary button line, Red = danger, Dark = glass panel.
    public static readonly Color Void = new Color32(0x0B, 0x11, 0x18, 255);          // full-screen backgrounds
    public static readonly Color Dark = new Color32(0x12, 0x1C, 0x26, 209);          // glass panel, ~82% alpha
    public static readonly Color Dim = new Color32(0x0B, 0x11, 0x18, 200);           // dimmer behind popups
    public static readonly Color Line = new Color32(0x2E, 0x46, 0x56, 255);          // panel borders
    public static readonly Color Grey = new Color32(0x3A, 0x55, 0x66, 255);          // secondary button line
    public static readonly Color Blue = new Color32(0x7F, 0xD4, 0xE6, 255);          // holo cyan
    public static readonly Color Amber = new Color32(0xE8, 0xB4, 0x6A, 255);         // boss, tier up, warnings
    public static readonly Color Green = new Color32(0x8F, 0xD1, 0x9E, 255);         // success
    public static readonly Color Red = new Color32(0xE5, 0x8A, 0x7E, 255);           // danger
    public static readonly Color Text = new Color32(0xE6, 0xEE, 0xF2, 255);
    public static readonly Color TextSoft = new Color32(0xC9, 0xD5, 0xDC, 255);      // body
    public static readonly Color TextMuted = new Color32(0x9A, 0xAE, 0xBA, 255);     // secondary
    public static readonly Color TextDim = new Color32(0x6F, 0x87, 0x96, 255);       // disabled
    public static readonly Color Common = new Color32(0xB8, 0xC4, 0xCC, 255);
    public static readonly Color Rare = new Color32(0x7F, 0xB8, 0xF0, 255);
    public static readonly Color Epic = new Color32(0xC3, 0x9B, 0xE8, 255);

    // Title = light, big headings. Body = regular. Value = semi-bold numbers and item names.
    // Label = condensed, UPPERCASE with wide spacing (section headers, buttons, HUD).
    public enum TextRole { Body, Title, Value, Label }

    static readonly string[] FontPaths =
        { "Fonts/Barlow-Regular SDF", "Fonts/Barlow-Light SDF", "Fonts/Barlow-SemiBold SDF", "Fonts/BarlowCondensed-SemiBold SDF" };
    static readonly TMP_FontAsset[] fonts = new TMP_FontAsset[4];
    static Sprite gear, buttonSprite, panelSprite, arrowSprite;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { System.Array.Clear(fonts, 0, fonts.Length); gear = buttonSprite = panelSprite = arrowSprite = null; }

    static TMP_FontAsset FontOf(TextRole role)
    {
        int i = (int)role;
        return fonts[i] != null ? fonts[i] : (fonts[i] = Resources.Load<TMP_FontAsset>(FontPaths[i]));
    }

    // An overlay canvas that scales with a 1920x1080 reference. Returns its root rect.
    public static RectTransform NewCanvas(string name, Transform parent, int sortingOrder)
    {
        var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.transform.SetParent(parent, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        return (RectTransform)go.transform;
    }

    // A rect that fits the part of the screen not covered by notches or rounded corners.
    // The math lives in the SafeArea component (it fits itself in Awake, which runs right here).
    public static RectTransform NewSafeArea(Transform parent)
    {
        var rt = NewRect("SafeArea", parent);
        rt.gameObject.AddComponent<SafeArea>();
        return rt;
    }

    // A coloured rect that fills its parent. blocksClicks = it takes touches, so nothing behind it is clicked.
    public static RectTransform NewPanel(Transform parent, string name, Color color, bool blocksClicks = false)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = blocksClicks;
        var rt = (RectTransform)go.transform;
        Anchor(rt, 0f, 0f, 1f, 1f);
        return rt;
    }

    // The holographic panel: glass, thin border, corner brackets and faint scanlines, all in one sprite.
    // The sprite carries its own colours, so the Image stays white.
    public static RectTransform NewGlassPanel(Transform parent, string name, bool blocksClicks = false)
    {
        RectTransform rt = NewPanel(parent, name, Color.white, blocksClicks);
        var image = rt.GetComponent<Image>();
        image.sprite = PanelSprite();
        image.type = Image.Type.Tiled;
        return rt;
    }

    public static TextMeshProUGUI NewText(Transform parent, string content, int size, TextAnchor anchor = TextAnchor.MiddleLeft,
                                          TextRole role = TextRole.Body, bool wrap = true)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<TextMeshProUGUI>();
        t.font = FontOf(role);
        t.fontSize = size;
        t.alignment = ToAlignment(anchor);
        t.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.color = Text;
        if (role == TextRole.Label)
        {
            t.fontStyle = FontStyles.UpperCase;
            t.characterSpacing = 8f;
        }
        t.text = content;
        t.raycastTarget = false;
        return t;
    }

    static TextAlignmentOptions ToAlignment(TextAnchor a)
    {
        switch (a)
        {
            case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
            case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
            case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
            case TextAnchor.MiddleLeft: return TextAlignmentOptions.Left;
            case TextAnchor.MiddleRight: return TextAlignmentOptions.Right;
            case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
            case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
            case TextAnchor.LowerRight: return TextAlignmentOptions.BottomRight;
            default: return TextAlignmentOptions.Center;
        }
    }

    // Width below 0 = shares the free width of its row. Only the button's own image takes clicks.
    // Outline style: a thin border and a faint fill in the given colour, a light label.
    public static Button NewButton(Transform parent, string label, Color color, float width, float height, int fontSize = 34)
    {
        var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button), typeof(PressScale));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.sprite = ButtonSprite();
        image.type = Image.Type.Sliced;
        image.color = color;
        var button = go.GetComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(PlayClick);

        TextMeshProUGUI t = NewText(go.transform, label, fontSize, TextAnchor.MiddleCenter, TextRole.Label);
        Anchor(t.rectTransform, 0f, 0f, 1f, 1f);
        Size(go.transform, width, height, width < 0f ? 1f : 0f);
        return button;
    }

    static void PlayClick() { Audio.PlayUI(SoundBank.Instance.uiClick); }

    public static void SetLabel(Button b, string text) => b.GetComponentInChildren<TMP_Text>().text = text;
    public static void SetColor(Button b, Color c) => ((Image)b.targetGraphic).color = c;

    // A vertical list container that fills its parent. Children need a height (Size).
    public static RectTransform NewVList(Transform parent, float spacing = 10f)
    {
        RectTransform rt = NewRect("List", parent);
        var g = rt.gameObject.AddComponent<VerticalLayoutGroup>();
        g.spacing = spacing;
        g.childControlWidth = g.childControlHeight = true;
        g.childForceExpandWidth = true;
        g.childForceExpandHeight = false;
        g.childAlignment = TextAnchor.UpperCenter;
        return rt;
    }

    // A horizontal row of the given height (in a list) that fills its parent (anchored).
    public static RectTransform NewHRow(Transform parent, float height, float spacing = 10f)
    {
        RectTransform rt = NewRect("Row", parent);
        var g = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
        g.spacing = spacing;
        g.childControlWidth = g.childControlHeight = true;
        g.childForceExpandWidth = false;
        g.childForceExpandHeight = true;
        Size(rt, -1f, height);
        return rt;
    }

    // A scrolling vertical list that fills its parent. Returns the content to add rows to.
    public static RectTransform NewScrollList(Transform parent, float spacing = 10f)
    {
        RectTransform view = NewRect("Scroll", parent);
        var catcher = view.gameObject.AddComponent<Image>();   // invisible, so dragging on empty space scrolls too
        catcher.color = Color.clear;
        view.gameObject.AddComponent<RectMask2D>();

        RectTransform content = NewRect("Content", view);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        var g = content.gameObject.AddComponent<VerticalLayoutGroup>();
        g.spacing = spacing;
        g.childControlWidth = g.childControlHeight = true;
        g.childForceExpandWidth = true;
        g.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;
        return content;
    }

    // Layout size inside a list or row. A value below 0 is left alone; flex above 0 shares the free space.
    public static void Size(Transform t, float width, float height, float flex = -1f)
    {
        var e = t.GetComponent<LayoutElement>();
        if (e == null) e = t.gameObject.AddComponent<LayoutElement>();
        if (width >= 0f) e.preferredWidth = width;
        if (height >= 0f) e.preferredHeight = height;
        if (flex >= 0f) e.flexibleWidth = flex;
    }

    // Places a rect by fractions of its parent (0,0 = bottom-left), with no offsets.
    public static void Anchor(RectTransform rt, float x0, float y0, float x1, float y1)
    {
        rt.anchorMin = new Vector2(x0, y0);
        rt.anchorMax = new Vector2(x1, y1);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    // The UI needs one EventSystem that reads the Input System package (the old input module would not see touches).
    public static void EnsureEventSystem()
    {
        if (Object.FindFirstObjectByType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        go.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
    }

    // A white gear (teeth + hole) drawn once in code, so the settings buttons need no asset. Tinted by the button.
    // Shared by the menu and the pause menu; it lives as long as the app, so it is never destroyed.
    public static Sprite GearSprite()
    {
        if (gear != null) return gear;
        const int size = 128;
        const float center = (size - 1) * 0.5f, hole = 18f, body = 44f, tooth = 58f;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x - center, dy = y - center;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float outer = Mathf.Lerp(body, tooth, Mathf.Clamp01(Mathf.Cos(8f * Mathf.Atan2(dy, dx)) * 3f + 0.5f));   // 8 teeth with sloped sides
                float alpha = Mathf.Clamp01(Mathf.Min(outer - r, r - hole) + 0.5f);   // one pixel of smoothing on both edges
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        tex.SetPixels32(pixels);
        tex.Apply(false, true);   // no readable copy kept in memory
        gear = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
        return gear;
    }

    // A light amber up arrow with an orange rim, drawn once in code in its own colours: leave the Image white.
    // Never destroyed (lives as long as the app).
    public static Sprite ArrowSprite()
    {
        if (arrowSprite != null) return arrowSprite;
        const int size = 64;
        const float rim = 6f;
        Color32 fill = new Color32(0xFF, 0xD8, 0x8A, 255), edgeColor = new Color32(0xE0, 0x74, 0x1E, 255);
        Vector2[] corners =   // texels, from the bottom left; the tip first, then clockwise
        {
            new Vector2(32f, 62f), new Vector2(62f, 31f), new Vector2(45f, 31f), new Vector2(45f, 2f),
            new Vector2(19f, 2f), new Vector2(19f, 31f), new Vector2(2f, 31f),
        };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Distance to the outline, negative inside (a ray to the right crosses it an odd number of times).
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float d = float.MaxValue;
                bool inside = false;
                for (int i = 0, j = corners.Length - 1; i < corners.Length; j = i++)
                {
                    Vector2 a = corners[j], edge = corners[i] - a, to = p - a;
                    d = Mathf.Min(d, (to - edge * Mathf.Clamp01(Vector2.Dot(to, edge) / edge.sqrMagnitude)).magnitude);
                    if (a.y > p.y != corners[i].y > p.y && to.x < edge.x * to.y / edge.y) inside = !inside;
                }
                if (inside) d = -d;

                Color32 c = Color32.Lerp(edgeColor, fill, Mathf.Clamp01(-rim - d + 0.5f));   // one texel of smoothing on both edges
                c.a = (byte)(Mathf.Clamp01(0.5f - d) * 255f);
                pixels[y * size + x] = c;
            }
        arrowSprite = MakeSprite(pixels, size, 100f, 0);
        return arrowSprite;
    }

    // White 9-sliced outline: opaque 3 texel border, ~14% opaque centre. Tinted by the button colour.
    // At 200 pixels per unit the border is 1.5 px on the 1920x1080 reference canvas. Never destroyed (lives as long as the app).
    public static Sprite ButtonSprite()
    {
        if (buttonSprite != null) return buttonSprite;
        const int size = 32, border = 3;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool edge = x < border || y < border || x >= size - border || y >= size - border;
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(edge ? 255 : 36));
            }
        buttonSprite = MakeSprite(pixels, size, 200f, border);
        return buttonSprite;
    }

    // Glass panel for Image.Type.Tiled: glass fill with faint cyan scanlines (1 px every 4 px), a 1 px line on the edge
    // and 12 px cyan corner brackets. The scanlines are in the centre texels, so they cost no extra draw or overdraw.
    // Centre is 128 texels wide (a multiple of 4), so a big panel is only a few tiled quads.
    static Sprite PanelSprite()
    {
        if (panelSprite != null) return panelSprite;
        const int size = 152, border = 12, bracket = 2;
        Color32 glass = Dark, line = Line, cyan = Blue;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int ex = Mathf.Min(x, size - 1 - x), ey = Mathf.Min(y, size - 1 - y);   // distance to the nearest edge on each axis
                Color32 c = glass;
                if (y % 4 == 0)   // 3.5% cyan over the glass
                    c = new Color32((byte)(glass.r + (cyan.r - glass.r) * 0.035f), (byte)(glass.g + (cyan.g - glass.g) * 0.035f),
                                    (byte)(glass.b + (cyan.b - glass.b) * 0.035f), glass.a);
                if (ex == 0 || ey == 0) c = line;
                if ((ey < bracket && ex < border) || (ex < bracket && ey < border)) { c = cyan; c.a = 220; }
                pixels[y * size + x] = c;
            }
        panelSprite = MakeSprite(pixels, size, 100f, border);
        return panelSprite;
    }

    static Sprite MakeSprite(Color32[] pixels, int size, float pixelsPerUnit, int border)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        tex.SetPixels32(pixels);
        tex.Apply(false, true);   // no readable copy kept in memory
        return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), pixelsPerUnit, 0, SpriteMeshType.FullRect,
                             new Vector4(border, border, border, border));
    }

    // The settings rows shared by the menu and the pause menu: Target FPS, Graphics, FPS counter.
    // refresh runs after a change, so the caller can rebuild its list with the new highlights.
    public static void AddSettingsRows(Transform body, System.Action refresh)
    {
        AddSectionTitle(body, "Target FPS");
        RectTransform row = NewHRow(body, 90f);
        foreach (int value in new[] { 60, 120 })
        {
            int v = value;
            Button b = NewButton(row, v + " FPS", PerformanceSettings.TargetFps == v ? Blue : Grey, -1f, 90f);
            b.onClick.AddListener(() => { PerformanceSettings.TargetFps = v; refresh(); });
        }

        AddSectionTitle(body, "Graphics");
        RectTransform gRow = NewHRow(body, 90f);
        string[] levels = { "LOW", "MEDIUM", "HIGH" };
        for (int i = 0; i < levels.Length; i++)
        {
            int v = i;
            Button b = NewButton(gRow, levels[i], PerformanceSettings.Graphics == v ? Blue : Grey, -1f, 90f);
            b.onClick.AddListener(() => { PerformanceSettings.Graphics = v; refresh(); });
        }

        bool showFps = PerformanceSettings.ShowFps;
        Button fpsToggle = NewButton(body, "FPS COUNTER: " + (showFps ? "ON" : "OFF"), showFps ? Blue : Grey, -1f, 90f);
        fpsToggle.onClick.AddListener(() => { PerformanceSettings.ShowFps = !showFps; refresh(); });

        AddVolumeRow(body, "Sound", Audio.SfxVolume, v => Audio.SfxVolume = v, refresh);
        AddVolumeRow(body, "Music", Audio.MusicVolume, v => Audio.MusicVolume = v, refresh);

        bool vibration = Haptics.Enabled;
        Button vibrationToggle = NewButton(body, "VIBRATION: " + (vibration ? "ON" : "OFF"), vibration ? Blue : Grey, -1f, 64f);
        vibrationToggle.onClick.AddListener(() => { Haptics.Enabled = !vibration; refresh(); });
    }

    static void AddSectionTitle(Transform body, string title)
    {
        TextMeshProUGUI t = NewText(body, title, 36, TextAnchor.MiddleCenter, TextRole.Label);
        t.color = TextMuted;
        Size(t.transform, -1f, 60f);
    }

    // One compact line: a label and OFF / 50% / 100%. The button closest to the saved volume is cyan.
    static void AddVolumeRow(Transform body, string title, float current, System.Action<float> set, System.Action refresh)
    {
        RectTransform row = NewHRow(body, 64f);
        TextMeshProUGUI label = NewText(row, title, 32, TextAnchor.MiddleLeft, TextRole.Label);
        label.color = TextMuted;
        Size(label.transform, 260f, 64f);

        string[] names = { "OFF", "50%", "100%" };
        float[] values = { 0f, 0.5f, 1f };
        int nearest = 0;
        for (int i = 1; i < values.Length; i++)
            if (Mathf.Abs(values[i] - current) < Mathf.Abs(values[nearest] - current)) nearest = i;

        for (int i = 0; i < values.Length; i++)
        {
            float v = values[i];
            Button b = NewButton(row, names[i], i == nearest ? Blue : Grey, -1f, 64f, 30);
            b.onClick.AddListener(() => { set(v); refresh(); });
        }
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        Anchor(rt, 0f, 0f, 1f, 1f);
        return rt;
    }
}

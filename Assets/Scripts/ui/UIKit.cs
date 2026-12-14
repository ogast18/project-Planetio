using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Small helpers for UI built in code (used by the menu). Layout is done with anchors for the big regions
// and layout groups for lists, so nothing has to be measured by hand. Everything here runs on actions only, never per frame.
public static class UIKit
{
    public static readonly Color Green = new Color(0.2f, 0.65f, 0.35f);
    public static readonly Color Blue = new Color(0.25f, 0.45f, 0.8f);
    public static readonly Color Grey = new Color(0.35f, 0.35f, 0.4f);
    public static readonly Color Red = new Color(0.75f, 0.25f, 0.25f);
    public static readonly Color Dark = new Color(0.12f, 0.14f, 0.18f, 1f);

    static Font font;
    static Sprite gear;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { font = null; gear = null; }

    static Font DefaultFont => font != null ? font : (font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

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

    public static Text NewText(Transform parent, string content, int size, TextAnchor anchor = TextAnchor.MiddleLeft)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = DefaultFont;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.alignment = anchor;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.color = Color.white;
        t.text = content;
        t.raycastTarget = false;
        return t;
    }

    // Width below 0 = shares the free width of its row. Only the button's own image takes clicks.
    public static Button NewButton(Transform parent, string label, Color color, float width, float height, int fontSize = 34)
    {
        var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.color = color;
        var button = go.GetComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(PlayClick);

        Text t = NewText(go.transform, label, fontSize, TextAnchor.MiddleCenter);
        Anchor(t.rectTransform, 0f, 0f, 1f, 1f);
        Size(go.transform, width, height, width < 0f ? 1f : 0f);
        return button;
    }

    static void PlayClick() { Audio.PlayUI(SoundBank.Instance.uiClick); }

    public static void SetLabel(Button b, string text) => b.GetComponentInChildren<Text>().text = text;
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

    // The settings rows shared by the menu and the pause menu: Target FPS, Graphics, FPS counter.
    // refresh runs after a change, so the caller can rebuild its list with the new highlights.
    public static void AddSettingsRows(Transform body, System.Action refresh)
    {
        Text fps = NewText(body, "Target FPS", 40, TextAnchor.MiddleCenter);
        Size(fps.transform, -1f, 60f);
        RectTransform row = NewHRow(body, 90f);
        foreach (int value in new[] { 60, 120 })
        {
            int v = value;
            Button b = NewButton(row, v + " FPS", PerformanceSettings.TargetFps == v ? Blue : Grey, -1f, 90f);
            b.onClick.AddListener(() => { PerformanceSettings.TargetFps = v; refresh(); });
        }

        Text graphics = NewText(body, "Graphics", 40, TextAnchor.MiddleCenter);
        Size(graphics.transform, -1f, 60f);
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

    // One compact line: a label and OFF / 50% / 100%. The button closest to the saved volume is blue.
    static void AddVolumeRow(Transform body, string title, float current, System.Action<float> set, System.Action refresh)
    {
        RectTransform row = NewHRow(body, 64f);
        Text label = NewText(row, title, 36, TextAnchor.MiddleLeft);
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

using UnityEngine;
using UnityEngine.UI;

// Warns the player when the base is hit while it is off screen: a "BASE UNDER ATTACK!" message and red glowing
// screen edges that pulse while hits keep coming and fade out a moment after the last one.
// Created by the GameManager, builds its own UI. It idles (no Update work) until a hit happens.
// The edges are 4 thin strips that share ONE small gradient texture, so there is no full-screen overdraw.
public class BaseAlertHud : MonoBehaviour
{
    [Header("Look (tune these)")]
    [Min(1f), Tooltip("Thickness of the red edge strips, in reference pixels (1080 = screen height)")]
    public float edgeSize = 130f;
    [Min(0.1f), Tooltip("Seconds the warning stays after the last hit before it is gone")]
    public float fadeOutSeconds = 1.75f;
    [Min(0.1f), Tooltip("Pulses per second while hits keep coming")]
    public float pulseSpeed = 2f;
    public Color color = new Color(1f, 0.1f, 0.05f);
    public string message = "BASE UNDER ATTACK!";

    const int TextureWidth = 32;
    const float StripLength = 3000f;       // longer than any screen edge, so the rotated strips always reach the corners

    Health baseHealth;
    Renderer baseRenderer;
    Camera cam;
    Texture2D gradient;
    GameObject root;
    RawImage[] edges = new RawImage[4];
    Text label;
    float lastHit = -999f;

    void Start()
    {
        PlayerBase b = PlayerBase.Instance;
        if (b == null) { enabled = false; return; }

        baseHealth = b.Health;
        baseRenderer = b.GetComponentInChildren<Renderer>();
        baseHealth.Damaged += OnBaseDamaged;
        BuildUI();
    }

    void OnDestroy()
    {
        if (baseHealth != null) baseHealth.Damaged -= OnBaseDamaged;
        if (gradient != null) Destroy(gradient);
    }

    void OnBaseDamaged(float amount)
    {
        if (BasePlacement.Instance != null && BasePlacement.Instance.IsPlacing) return;
        if (BaseVisible()) return;

        lastHit = Time.time;
        if (!root.activeSelf) root.SetActive(true);
    }

    // Is the base (roughly) on screen? Checked only when a hit lands, not every frame.
    // shortcut: uses the first renderer's bounds as a circle, so a very big base may count as off screen a bit early; upgrade to all corners if it matters.
    bool BaseVisible()
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return true;

        Vector3 c = baseRenderer != null ? baseRenderer.bounds.center : baseHealth.transform.position;
        float r = baseRenderer != null ? Mathf.Max(baseRenderer.bounds.extents.x, baseRenderer.bounds.extents.z) : 0f;

        Vector3 p = cam.WorldToViewportPoint(c);
        if (p.z <= 0f) return false;
        float hx = Mathf.Abs(cam.WorldToViewportPoint(c + cam.transform.right * r).x - p.x);
        float hy = hx * cam.aspect;
        return p.x > -hx && p.x < 1f + hx && p.y > -hy && p.y < 1f + hy;
    }

    void Update()
    {
        if (!root.activeSelf) return;

        float fade = 1f - (Time.time - lastHit) / fadeOutSeconds;
        if (fade <= 0f)
        {
            root.SetActive(false);
            return;
        }

        float pulse = 0.65f + 0.35f * Mathf.Sin(Time.time * pulseSpeed * 6.2832f);
        Color c = color;
        c.a = fade * pulse;
        for (int i = 0; i < edges.Length; i++) edges[i].color = c;

        c.a = Mathf.Min(1f, fade * 2f);        // the message stays solid and only fades in the last half
        label.color = c;
    }

    // ---- UI (built in code) ------------------------------------------------------------

    void BuildUI()
    {
        // One tiny horizontal gradient: opaque at the left edge, transparent to the right (soft curve).
        gradient = new Texture2D(TextureWidth, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[TextureWidth];
        for (int x = 0; x < TextureWidth; x++)
        {
            float t = 1f - x / (float)(TextureWidth - 1);
            pixels[x] = new Color32(255, 255, 255, (byte)(t * t * 255f));
        }
        gradient.SetPixels32(pixels);
        gradient.Apply(false, true);           // no mipmaps, and free the CPU copy

        root = new GameObject("BaseAlertUI", typeof(Canvas), typeof(CanvasScaler));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;              // under the end screen (100); no raycaster, so it never blocks touches

        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // Left and right stretch along the edge. Top and bottom are the same strip turned by 90 degrees.
        RawImage left = NewEdge("Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(edgeSize, 0f), 0f);
        RawImage right = NewEdge("Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(edgeSize, 0f), 0f);
        right.uvRect = new Rect(1f, 0f, -1f, 1f);       // mirrored, so it is opaque at the right edge
        RawImage top = NewEdge("Top", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(edgeSize, StripLength), -90f);
        RawImage bottom = NewEdge("Bottom", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(edgeSize, StripLength), 90f);
        top.rectTransform.anchoredPosition = new Vector2(0f, -edgeSize * 0.5f);     // centre pivot: move the strip in from the edge
        bottom.rectTransform.anchoredPosition = new Vector2(0f, edgeSize * 0.5f);
        edges[0] = left; edges[1] = right; edges[2] = top; edges[3] = bottom;

        var go = new GameObject("Message", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(root.transform, false);
        label = go.GetComponent<Text>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 56;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.UpperCenter;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.raycastTarget = false;
        label.text = message;
        var rt = label.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -110f);    // under the enemies-left counter
        rt.sizeDelta = new Vector2(1200f, 80f);

        root.SetActive(false);
    }

    RawImage NewEdge(string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 size, float rotation)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
        go.transform.SetParent(root.transform, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.sizeDelta = size;
        rt.anchoredPosition = Vector2.zero;
        rt.localRotation = Quaternion.Euler(0f, 0f, rotation);

        var img = go.GetComponent<RawImage>();
        img.texture = gradient;
        img.raycastTarget = false;
        return img;
    }
}

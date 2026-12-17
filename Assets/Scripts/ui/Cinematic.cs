using UnityEngine;
using UnityEngine.UI;

// Black film bars at the top and bottom of the screen, for moments where the player does nothing
// (the base landing and take-off). Cinematic.Show(true) slides them in, Show(false) slides them out.
// Built in code on first use; no scene setup. Its canvas sits above the HUD but below the pause menu.
// While it is on, every other screen canvas (HUD, sticks, wave texts) is hidden, and IsOn lets timers wait.
public static class Cinematic
{
    const float BarHeight = 0.11f;     // of the screen height, each bar
    const float SlideTime = 0.35f;
    const int SortingOrder = 92;       // HUD is 90, pause menu 95

    static Bars bars;
    static readonly System.Collections.Generic.List<Canvas> hidden = new System.Collections.Generic.List<Canvas>();

    public static bool IsOn { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { bars = null; hidden.Clear(); IsOn = false; }

    public static void Show(bool on)
    {
        if (bars == null)                // destroyed by a scene load, or never made
        {
            hidden.Clear();              // those canvases went with the old scene
            IsOn = false;
            if (!on) return;
            bars = Build();
        }
        if (on != IsOn) HideOthers(on);
        IsOn = on;
        bars.target = on ? 1f : 0f;
        bars.enabled = true;
    }

    // Runs only when the cinematic starts or ends, never per frame.
    static void HideOthers(bool hide)
    {
        if (hide)
        {
            Canvas own = bars.GetComponent<Canvas>();
            foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (c == own || !c.enabled || !c.isRootCanvas || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                c.enabled = false;
                hidden.Add(c);
            }
            return;
        }
        foreach (Canvas c in hidden) if (c != null) c.enabled = true;
        hidden.Clear();
    }

    static Bars Build()
    {
        RectTransform root = UIKit.NewCanvas("CinematicBars", null, SortingOrder);
        var b = root.gameObject.AddComponent<Bars>();
        b.top = NewBar(root, "Top");
        b.bottom = NewBar(root, "Bottom");
        b.Apply();                       // start off-screen
        b.enabled = false;
        return b;
    }

    static RectTransform NewBar(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = Color.black;
        img.raycastTarget = false;       // never blocks touches
        var rt = (RectTransform)go.transform;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return rt;
    }

    // Moves the bars while a slide is running, then switches itself off.
    class Bars : MonoBehaviour
    {
        public RectTransform top, bottom;
        public float target;
        float progress;                  // 0 = off-screen, 1 = in place

        void Update()
        {
            progress = Mathf.MoveTowards(progress, target, Time.unscaledDeltaTime / SlideTime);
            Apply();
            if (progress == target) enabled = false;
        }

        // Anchors are screen fractions, so the bars fit any aspect ratio. They may sit past the screen edge.
        public void Apply()
        {
            float hidden = (1f - progress) * BarHeight;
            top.anchorMin = new Vector2(0f, 1f - BarHeight + hidden);
            top.anchorMax = new Vector2(1f, 1f + hidden);
            bottom.anchorMin = new Vector2(0f, -hidden);
            bottom.anchorMax = new Vector2(1f, BarHeight - hidden);
        }
    }
}

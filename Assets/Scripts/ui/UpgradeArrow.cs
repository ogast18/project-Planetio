using UnityEngine;
using UnityEngine.UI;

// The amber arrow that says "this can be built or upgraded now". It sits in the top right corner of its parent and
// pulses softly. Every arrow has its own nested Canvas: a pulsing graphic makes its canvas rebuild its batch every frame,
// and this way that is one quad instead of the whole menu. The cost is one draw call per arrow, and only a few show at
// once. No raycaster, so taps go through to the button below.
public class UpgradeArrow : MonoBehaviour
{
    const float Size = 44f;            // reference pixels
    const float Speed = 4.5f;          // radians per second of the pulse
    const float MinAlpha = 0.65f;
    const float MaxScale = 1.12f;

    CanvasRenderer look;

    public static GameObject Add(Transform parent)
    {
        var go = new GameObject("UpgradeArrow", typeof(RectTransform), typeof(Canvas), typeof(Image), typeof(UpgradeArrow));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = Vector2.one;
        rt.sizeDelta = new Vector2(Size, Size);
        rt.anchoredPosition = new Vector2(-Size * 0.5f, -Size * 0.5f);   // the pivot stays central, so it grows around itself

        var image = go.GetComponent<Image>();
        image.sprite = UIKit.ArrowSprite();
        image.color = UIKit.Amber;
        image.raycastTarget = false;
        return go;
    }

    // On the corner of the picture itself: an icon keeps its aspect, so its rect can be much wider than what is drawn.
    public static void AddToIcon(Image icon)
    {
        Transform at = icon.transform;
        if (icon.sprite != null)
        {
            var box = new GameObject("IconBox", typeof(RectTransform), typeof(AspectRatioFitter));
            box.transform.SetParent(at, false);
            var fit = box.GetComponent<AspectRatioFitter>();
            fit.aspectRatio = icon.sprite.rect.width / icon.sprite.rect.height;
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            at = box.transform;
        }
        // Half past the side edge, so a small icon is not covered. Not past the top: the scroll lists clip there.
        ((RectTransform)Add(at).transform).anchoredPosition = new Vector2(0f, -Size * 0.5f);
    }

    void Awake() { look = GetComponent<CanvasRenderer>(); }

    // Unscaled time, and the same clock for all, so the arrows pulse together.
    void Update()
    {
        float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Speed);
        look.SetAlpha(Mathf.Lerp(MinAlpha, 1f, k));
        float s = Mathf.Lerp(1f, MaxScale, k);
        transform.localScale = new Vector3(s, s, 1f);
    }
}

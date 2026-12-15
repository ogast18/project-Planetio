using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// One-time "WAVE 1 / 3" announcement: an amber band across the screen, the text slides in from the left,
// holds in the centre and slides out to the right. It runs only while Show is playing (a coroutine, no per-frame strings).
// Uses scaled time on purpose, so pausing the game freezes it.
public class WaveBanner : MonoBehaviour
{
    const float BandHeight = 110f, LineHeight = 4f, TextWidth = 1200f;
    const float FadeIn = 0.15f, SlideIn = 0.35f, Hold = 1.2f, SlideOut = 0.35f, FadeOut = 0.15f;

    RectTransform root, label;
    CanvasGroup band;
    TextMeshProUGUI text;

    // Builds the banner under the given (full screen, not safe area) canvas rect. It starts switched off.
    public static WaveBanner Create(RectTransform canvas)
    {
        RectTransform rt = UIKit.NewPanel(canvas, "Wave Banner", Color.clear);
        var banner = rt.gameObject.AddComponent<WaveBanner>();
        banner.root = rt;

        // The band and its two edge lines fade together; the text sits on top and is not part of the fade.
        RectTransform bandRt = UIKit.NewPanel(rt, "Band", new Color(UIKit.Amber.r, UIKit.Amber.g, UIKit.Amber.b, 0.85f));
        bandRt.anchorMin = new Vector2(0f, 0.5f);
        bandRt.anchorMax = new Vector2(1f, 0.5f);
        bandRt.pivot = new Vector2(0.5f, 0.5f);
        bandRt.anchoredPosition = Vector2.zero;
        bandRt.sizeDelta = new Vector2(0f, BandHeight);
        banner.band = bandRt.gameObject.AddComponent<CanvasGroup>();
        banner.band.blocksRaycasts = false;
        AddLine(bandRt, 1f);
        AddLine(bandRt, 0f);

        banner.text = UIKit.NewText(rt, "", 64, TextAnchor.MiddleCenter, UIKit.TextRole.Label, false);
        banner.text.color = UIKit.Void;
        banner.label = banner.text.rectTransform;
        banner.label.anchorMin = banner.label.anchorMax = banner.label.pivot = new Vector2(0.5f, 0.5f);
        banner.label.sizeDelta = new Vector2(TextWidth, BandHeight);

        rt.gameObject.SetActive(false);
        return banner;
    }

    // A thin brighter line along the top (edge = 1) or bottom (edge = 0) of the band.
    static void AddLine(RectTransform band, float edge)
    {
        RectTransform line = UIKit.NewPanel(band, "Line", Color.Lerp(UIKit.Amber, Color.white, 0.4f));
        line.anchorMin = new Vector2(0f, edge);
        line.anchorMax = new Vector2(1f, edge);
        line.pivot = new Vector2(0.5f, edge);
        line.anchoredPosition = Vector2.zero;
        line.sizeDelta = new Vector2(0f, LineHeight);
    }

    public void Show(string message)
    {
        // The wave HUD is switched off while the end screen is up; a coroutine cannot start under an inactive parent.
        if (!root.parent.gameObject.activeInHierarchy) return;
        text.text = message;
        root.gameObject.SetActive(true);
        StopAllCoroutines();
        StartCoroutine(Play());
    }

    IEnumerator Play()
    {
        float off = root.rect.width * 0.5f + TextWidth * 0.5f;   // text fully off screen
        label.anchoredPosition = new Vector2(-off, 0f);

        for (float t = 0f; t < FadeIn; t += Time.deltaTime) { band.alpha = t / FadeIn; yield return null; }
        band.alpha = 1f;

        for (float t = 0f; t < SlideIn; t += Time.deltaTime)
        {
            float k = 1f - t / SlideIn;
            label.anchoredPosition = new Vector2(-off * k * k * k, 0f);   // ease-out
            yield return null;
        }
        label.anchoredPosition = Vector2.zero;

        for (float t = 0f; t < Hold; t += Time.deltaTime) yield return null;

        for (float t = 0f; t < SlideOut; t += Time.deltaTime)
        {
            float k = t / SlideOut;
            label.anchoredPosition = new Vector2(off * k * k * k, 0f);   // ease-in
            yield return null;
        }
        label.anchoredPosition = new Vector2(off, 0f);

        for (float t = 0f; t < FadeOut; t += Time.deltaTime) { band.alpha = 1f - t / FadeOut; yield return null; }
        root.gameObject.SetActive(false);
    }
}

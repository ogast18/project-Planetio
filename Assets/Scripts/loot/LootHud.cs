using System.Text;
using UnityEngine;
using UnityEngine.UI;

// Top-right counter of this round's loot, plus a short "Blueprint: Laser T2" message when one is picked up.
// Made by GameManager. It has its own canvas because its text changes often, and it rebuilds the text
// only when RoundLoot changes, never per frame.
public class LootHud : MonoBehaviour
{
    const float ToastSeconds = 2f;

    Text counter, toast;
    float toastTimer;
    int lastBlueprintCount;
    readonly StringBuilder sb = new StringBuilder();

    void Awake()
    {
        var canvasGo = new GameObject("LootCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;       // below GameManager's canvas, so the end screen covers it

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform safe = UIKit.NewSafeArea(canvasGo.transform);   // keeps the texts off notches and rounded corners

        counter = NewText("Counter", safe, 38, TextAnchor.UpperRight);
        var rt = counter.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-28f, -28f);
        rt.sizeDelta = new Vector2(500f, 400f);
        counter.supportRichText = true;

        toast = NewText("Toast", safe, 56, TextAnchor.MiddleCenter);
        rt = toast.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -120f);
        rt.sizeDelta = new Vector2(1200f, 90f);
        toast.color = new Color(0.45f, 0.7f, 1f);
        toast.enabled = false;

        // Subscribed in Awake (not OnEnable) because we switch ourselves off between toasts.
        RoundLoot.Changed += Refresh;
        Refresh();
        enabled = false;    // Update only runs while a toast is showing
    }

    void OnDestroy() { RoundLoot.Changed -= Refresh; }

    void Refresh()
    {
        sb.Clear();
        foreach (var kv in RoundLoot.Materials)
            sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(kv.Key.color)).Append('>')
              .Append(kv.Key.displayName).Append(' ').Append(kv.Value).Append("</color>\n");
        if (RoundLoot.Blueprints.Count > 0) sb.Append("Blueprints ").Append(RoundLoot.Blueprints.Count);
        counter.text = sb.ToString();

        int count = RoundLoot.Blueprints.Count;
        if (count > lastBlueprintCount)
        {
            toast.text = "Blueprint: " + RoundLoot.Blueprints[count - 1].DisplayName;
            toast.enabled = true;
            toastTimer = ToastSeconds;
            enabled = true;
        }
        lastBlueprintCount = count;
    }

    void Update()
    {
        toastTimer -= Time.unscaledDeltaTime;
        if (toastTimer > 0f) return;
        toast.enabled = false;
        enabled = false;
    }

    static Text NewText(string name, Transform parent, int size, TextAnchor anchor)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.alignment = anchor;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.color = Color.white;
        t.raycastTarget = false;
        return t;
    }
}

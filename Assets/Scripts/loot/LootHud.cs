using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Top-right list of this round's loot (icon + amount per material), plus a short "Blueprint: Laser T2" message when one is picked up.
// Made by GameManager. It has its own canvas because its text changes often, and it rebuilds the text
// only when RoundLoot changes, never per frame.
public class LootHud : MonoBehaviour
{
    const float ToastSeconds = 2f;

    const float RowHeight = 52f;

    struct Row { public Image icon; public TextMeshProUGUI text; }

    TextMeshProUGUI counter, toast;     // counter = the "Blueprints N" line under the material rows
    RectTransform safe;
    readonly List<Row> rows = new List<Row>();
    float toastTimer;
    int lastBlueprintCount;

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

        safe = UIKit.NewSafeArea(canvasGo.transform);   // keeps the texts off notches and rounded corners

        counter = UIKit.NewText(safe, "", 38, TextAnchor.UpperRight, UIKit.TextRole.Value, false);
        var rt = counter.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-28f, -28f);
        rt.sizeDelta = new Vector2(500f, 400f);

        toast = UIKit.NewText(safe, "", 56, TextAnchor.MiddleCenter, UIKit.TextRole.Label, false);
        rt = toast.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -120f);
        rt.sizeDelta = new Vector2(1200f, 90f);
        toast.color = UIKit.Blue;
        toast.enabled = false;

        // Subscribed in Awake (not OnEnable) because we switch ourselves off between toasts.
        RoundLoot.Changed += Refresh;
        Refresh();
        enabled = false;    // Update only runs while a toast is showing
    }

    void OnDestroy() { RoundLoot.Changed -= Refresh; }

    // One line per material: icon at the right edge, "Name 24" to its left. Rows are made once and reused.
    void ShowRow(int i, LootMaterial m, int amount)
    {
        if (i == rows.Count)
        {
            var img = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(safe, false);
            img.preserveAspect = true;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-28f, -28f - i * RowHeight);
            rt.sizeDelta = new Vector2(RowHeight - 4f, RowHeight - 4f);

            var text = UIKit.NewText(safe, "", 38, TextAnchor.MiddleRight, UIKit.TextRole.Value, false);
            rt = text.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-28f - RowHeight, -28f - i * RowHeight);
            rt.sizeDelta = new Vector2(440f, RowHeight - 4f);
            rows.Add(new Row { icon = img, text = text });
        }
        Row row = rows[i];
        row.icon.gameObject.SetActive(true);
        row.text.gameObject.SetActive(true);
        row.icon.sprite = m.icon;
        row.icon.enabled = m.icon != null;
        row.text.color = m.color;
        row.text.text = m.displayName + " " + amount;
    }

    void Refresh()
    {
        int used = 0;
        foreach (var kv in RoundLoot.Materials) ShowRow(used++, kv.Key, kv.Value);
        for (int i = used; i < rows.Count; i++)
        {
            rows[i].icon.gameObject.SetActive(false);
            rows[i].text.gameObject.SetActive(false);
        }

        // The blueprint count sits under the material rows.
        counter.rectTransform.anchoredPosition = new Vector2(-28f, -28f - used * RowHeight);
        counter.text = RoundLoot.Blueprints.Count > 0 ? "Blueprints " + RoundLoot.Blueprints.Count : "";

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
}

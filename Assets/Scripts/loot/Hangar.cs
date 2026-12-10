using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

// The hangar: a full-screen panel opened from the end screen. One row per item that has a blueprint in
// LootSettings.allBlueprints (hulls, turrets, then the base) with its level, a SELECT button and ONE action button
// (build / level up / tier up). PLAY leaves through onPlay (GameManager.Restart).
// Built in code like the end screen. Everything runs on clicks only; it works while Time.timeScale is 0.
public class Hangar : MonoBehaviour
{
    const float RowHeight = 90f;
    const float FirstRowY = -100f;

    static readonly Color Green = new Color(0.2f, 0.65f, 0.35f);
    static readonly Color Blue = new Color(0.25f, 0.45f, 0.8f);
    static readonly Color Grey = new Color(0.35f, 0.35f, 0.4f);

    // What PLAY does. GameManager sets it.
    public Action onPlay;

    class Row
    {
        public ScriptableObject item;
        public Text status;
        public Button select, action;
        public Image selectImage;
        public Text selectLabel, actionLabel;
    }

    readonly List<Row> rows = new List<Row>();
    readonly List<MaterialAmount> cost = new List<MaterialAmount>();
    readonly StringBuilder sb = new StringBuilder();
    Font font;
    GameObject panel;
    Text materialsText;

    public void Show()
    {
        if (panel == null) Build();
        panel.SetActive(true);
        Refresh();
    }

    // ---- Content ----------------------------------------------------------------

    void Refresh()
    {
        // Material bar.
        sb.Clear();
        LootMaterial[] mats = LootSettings.Instance.allMaterials;
        if (mats != null)
            foreach (LootMaterial m in mats)
            {
                if (m == null) continue;
                sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(m.color)).Append('>')
                  .Append(m.displayName).Append(' ').Append(Inventory.Count(m)).Append("</color>     ");
            }
        materialsText.text = sb.ToString();

        foreach (Row r in rows) RefreshRow(r);
    }

    void RefreshRow(Row r)
    {
        ScriptableObject item = r.item;
        int level = Progression.Level(item);
        bool isBase = item is BaseStats;

        // "T2 · Lv 14" (the base only has tiers)
        sb.Clear();
        if (level < 1) sb.Append("Not built");
        else
        {
            sb.Append('T').Append(Progression.Tier(item));
            if (!isBase) sb.Append(" · Lv ").Append(level);
        }
        r.status.text = sb.ToString();

        // SELECT: built hulls and turrets only. The equipped one is highlighted.
        bool canSelect = !isBase && level >= 1;
        r.select.gameObject.SetActive(canSelect);
        if (canSelect)
        {
            bool selected = item.name == (item is HullStats ? Inventory.SelectedHull : Inventory.SelectedTurret);
            r.selectImage.color = selected ? Green : Grey;
            r.selectLabel.text = selected ? "SELECTED" : "SELECT";
        }

        // The one action button.
        Progression.Action action = Progression.NextAction(item);
        sb.Clear();
        sb.Append(action == Progression.Action.Build ? "BUILD"
                : action == Progression.Action.LevelUp ? "LEVEL UP"
                : action == Progression.Action.TierUp ? "TIER UP" : "MAX");

        bool affordable = false;
        if (action != Progression.Action.Max)
        {
            bool hasBlueprint = Progression.HasBlueprintForNext(item);
            if (!hasBlueprint || !Progression.GetCost(item, cost))
            {
                int tier = action == Progression.Action.Build ? 1 : Progression.Tier(item) + 1;
                sb.Append(" (needs Blueprint T").Append(tier).Append(')');
            }
            else
            {
                if (cost.Count > 0) sb.Append(" (");
                for (int i = 0; i < cost.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(cost[i].material.displayName).Append(' ').Append(cost[i].amount);
                }
                if (cost.Count > 0) sb.Append(')');
                affordable = Progression.CanAfford(cost);
            }
        }
        r.actionLabel.text = sb.ToString();
        r.action.interactable = affordable;
    }

    void OnAction(ScriptableObject item)
    {
        Progression.TryUpgrade(item);
        Refresh();
    }

    void OnSelect(ScriptableObject item)
    {
        Progression.Select(item);
        Refresh();
    }

    // ---- UI (built in code) -----------------------------------------------------

    void Build()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var canvasGo = new GameObject("HangarUI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200;                   // above the end screen (100)

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // Opaque full-screen background; it also catches touches so nothing behind it is clicked.
        panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(canvasGo.transform, false);
        Stretch((RectTransform)panel.transform);
        panel.GetComponent<Image>().color = new Color(0.07f, 0.08f, 0.1f, 1f);

        // Top bar: the player's materials.
        materialsText = NewText("Materials", panel.transform, 40, TextAnchor.MiddleCenter);
        Place(materialsText.rectTransform, new Vector2(0f, -10f), new Vector2(1920f, 80f), centered: true);

        // Rows.
        List<ScriptableObject> items = Progression.Items;
        if (items.Count == 0)
        {
            Text none = NewText("None", panel.transform, 44, TextAnchor.MiddleCenter);
            none.text = "No upgrades set up";
            Place(none.rectTransform, new Vector2(0f, FirstRowY), new Vector2(1920f, 90f), centered: true);
        }
        for (int i = 0; i < items.Count; i++)
        {
            var row = new Row { item = items[i] };
            float y = FirstRowY - i * RowHeight;

            Text name = NewText("Name", panel.transform, 36, TextAnchor.MiddleLeft);
            name.text = items[i].name;
            Place(name.rectTransform, new Vector2(40f, y), new Vector2(320f, RowHeight - 6f));

            row.status = NewText("Status", panel.transform, 34, TextAnchor.MiddleLeft);
            Place(row.status.rectTransform, new Vector2(360f, y), new Vector2(260f, RowHeight - 6f));

            ScriptableObject item = items[i];
            row.select = NewButton("Select", panel.transform, new Vector2(640f, y), new Vector2(220f, RowHeight - 10f), 30,
                out row.selectImage, out row.selectLabel);
            row.select.onClick.AddListener(() => OnSelect(item));

            row.action = NewButton("Action", panel.transform, new Vector2(880f, y), new Vector2(1000f, RowHeight - 10f), 30,
                out Image actionImage, out row.actionLabel);
            actionImage.color = Blue;
            row.action.onClick.AddListener(() => OnAction(item));

            rows.Add(row);
        }

        // Bottom: PLAY.
        Button play = NewButton("Play", panel.transform, new Vector2(0f, 30f), new Vector2(420f, 100f), 56,
            out Image playImage, out Text playLabel, bottom: true);
        playImage.color = Green;
        playLabel.text = "PLAY";
        play.onClick.AddListener(() => onPlay?.Invoke());
    }

    // A button with its label. Only the button's own image takes clicks.
    Button NewButton(string name, Transform parent, Vector2 pos, Vector2 size, int fontSize,
        out Image image, out Text label, bool bottom = false)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        if (bottom) Place(rt, pos, size, centered: true, fromBottom: true);
        else Place(rt, pos, size);

        image = go.GetComponent<Image>();
        var button = go.GetComponent<Button>();
        button.targetGraphic = image;

        label = NewText("Label", go.transform, fontSize, TextAnchor.MiddleCenter);
        Stretch(label.rectTransform);
        return button;
    }

    Text NewText(string name, Transform parent, int size, TextAnchor anchor)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.alignment = anchor;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.color = Color.white;
        t.raycastTarget = false;
        return t;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    // Top-left anchored by default (x from the left, y down from the top); centered = top-centre / bottom-centre.
    static void Place(RectTransform rt, Vector2 pos, Vector2 size, bool centered = false, bool fromBottom = false)
    {
        float ax = centered ? 0.5f : 0f;
        float ay = fromBottom ? 0f : 1f;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(ax, ay);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }
}

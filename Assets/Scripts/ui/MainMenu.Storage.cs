using TMPro;
using UnityEngine;
using UnityEngine.UI;

// STORAGE page: every material grouped by rarity, as cards with their count (the only menu page that shows materials),
// and the blueprint collection in a popup.
public partial class MainMenu
{
    static readonly string[] RarityNames = { "COMMON", "RARE", "EPIC" };
    static readonly Color[] RarityColors = { UIKit.Common, UIKit.Rare, UIKit.Epic };
    static readonly string[] BlueprintGroups = { "HULLS", "TURRETS", "BASE", "ATTRIBUTES" };
    const int AttributeGroup = 3;

    void BuildStorage()
    {
        TextMeshProUGUI title = UIKit.NewText(pageRoot, "STORAGE", 64, TextAnchor.MiddleLeft, UIKit.TextRole.Title);
        UIKit.Anchor(title.rectTransform, 0.03f, 0.88f, 0.5f, 0.99f);

        Blueprint[] all = LootSettings.Instance.allBlueprints;
        int owned = 0, total = 0;
        if (all != null)
            foreach (Blueprint b in all)
                if (b != null) { total++; if (Inventory.Owns(b)) owned++; }
        Button blueprints = UIKit.NewButton(pageRoot, "BLUEPRINTS  " + owned + "/" + total, UIKit.Blue, -1f, 0f, 36);
        UIKit.Anchor((RectTransform)blueprints.transform, 0.64f, 0.89f, 0.97f, 0.99f);
        blueprints.onClick.AddListener(OpenBlueprints);

        RectTransform list = UIKit.NewScrollList(pageRoot, 16f);
        UIKit.Anchor((RectTransform)list.parent, 0.03f, 0.03f, 0.97f, 0.85f);
        LootMaterial[] mats = LootSettings.Instance.allMaterials;
        if (mats == null) return;

        // One header and one row of cards (3 per row) for each rarity that has materials.
        for (int r = 0; r < RarityNames.Length; r++)
        {
            RectTransform row = null;
            int inRow = 0;
            foreach (LootMaterial m in mats)
            {
                if (m == null || (int)m.rarity != r) continue;
                if (row == null)
                {
                    TextMeshProUGUI header = UIKit.NewText(list, RarityNames[r], 36, TextAnchor.MiddleLeft, UIKit.TextRole.Label);
                    header.color = RarityColors[r];
                    UIKit.Size(header.transform, -1f, 50f);
                }
                if (row == null || inRow == 3)
                {
                    if (row != null) FillRow(row, inRow);
                    row = UIKit.NewHRow(list, 150f, 16f);
                    inRow = 0;
                }
                AddMaterialCard(row, m, RarityColors[r]);
                inRow++;
            }
            if (row != null) FillRow(row, inRow);
        }
    }

    // Empty space after the last cards, so every card keeps the same width.
    static void FillRow(RectTransform row, int used)
    {
        for (int i = used; i < 3; i++)
        {
            var spacer = new GameObject("Spacer", typeof(RectTransform));
            spacer.transform.SetParent(row, false);
            UIKit.Size(spacer.transform, -1f, -1f, 1f);
        }
    }

    // A card: the material's icon (a square in its pickup colour if it has none), the name, the count.
    static void AddMaterialCard(RectTransform row, LootMaterial m, Color rarityColor)
    {
        RectTransform card = UIKit.NewGlassPanel(row, m.displayName);
        UIKit.Size(card, -1f, -1f, 1f);

        RectTransform swatch = UIKit.NewPanel(card, "Swatch", m.icon != null ? Color.white : m.color);
        UIKit.Anchor(swatch, 0.04f, 0.12f, 0.24f, 0.88f);
        if (m.icon != null)
        {
            var img = swatch.GetComponent<Image>();
            img.sprite = m.icon;        // full-colour art: keep the Image white
            img.preserveAspect = true;
        }

        TextMeshProUGUI name = UIKit.NewText(card, m.displayName, 34, TextAnchor.MiddleLeft, UIKit.TextRole.Value);
        UIKit.Anchor(name.rectTransform, 0.27f, 0.5f, 0.97f, 0.92f);
        name.color = rarityColor;

        TextMeshProUGUI count = UIKit.NewText(card, Inventory.Count(m).ToString(), 52, TextAnchor.MiddleLeft, UIKit.TextRole.Value);
        UIKit.Anchor(count.rectTransform, 0.27f, 0.08f, 0.97f, 0.55f);
    }

    // Every blueprint of the game, grouped HULLS / TURRETS / BASE / ATTRIBUTES: one row per item with its icon and a badge
    // per tier, green = owned, grey = locked.
    void OpenBlueprints()
    {
        RectTransform body = OpenPopup("Blueprints", true, out RectTransform footer);
        // Groups 0..2 are the hangar's 3D tabs; the last one is the base attributes (not the LOADOUTS tab, also 3).
        for (int group = 0; group < BlueprintGroups.Length; group++)
        {
            TextMeshProUGUI header = UIKit.NewText(body, BlueprintGroups[group], 36, TextAnchor.MiddleLeft, UIKit.TextRole.Label);
            header.color = UIKit.Amber;
            UIKit.Size(header.transform, -1f, 50f);

            foreach (ScriptableObject item in Progression.Items)
            {
                if (group == AttributeGroup ? !(item is BaseAttribute) : !InTab(item, group)) continue;
                RectTransform row = UIKit.NewHRow(body, 80f, 12f);

                bool any = false;
                for (int tier = 1; tier <= 3; tier++)
                {
                    Blueprint b = Progression.BlueprintFor(item, tier);
                    if (b != null && Inventory.Owns(b)) any = true;
                }
                Image icon = AddIcon(row, item, any, 36);
                UIKit.Size(icon.transform, 80f, -1f);

                UIKit.Size(UIKit.NewText(row, item.name, 32, TextAnchor.MiddleLeft, UIKit.TextRole.Value).transform, -1f, -1f, 1f);

                for (int tier = 1; tier <= 3; tier++)
                {
                    Blueprint b = Progression.BlueprintFor(item, tier);
                    if (b == null) continue;
                    bool have = Inventory.Owns(b);
                    RectTransform badge = UIKit.NewPanel(row, "T" + tier, have ? UIKit.Green : UIKit.Grey);
                    UIKit.Size(badge, 90f, -1f);
                    TextMeshProUGUI t = UIKit.NewText(badge, "T" + tier, 30, TextAnchor.MiddleCenter, UIKit.TextRole.Label);
                    t.color = have ? UIKit.Void : UIKit.Text;   // dark text on the light green badge
                    UIKit.Anchor(t.rectTransform, 0f, 0f, 1f, 1f);
                }
            }
        }
        AddClose(footer, "CLOSE");
    }
}

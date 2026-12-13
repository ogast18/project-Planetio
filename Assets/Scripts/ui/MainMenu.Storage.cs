using UnityEngine;
using UnityEngine.UI;

// STORAGE page: every material with its count (the only menu page that shows materials), and the blueprint list.
public partial class MainMenu
{
    void BuildStorage()
    {
        Text title = UIKit.NewText(pageRoot, "STORAGE", 64);
        UIKit.Anchor(title.rectTransform, 0.03f, 0.88f, 0.5f, 0.99f);

        Button blueprints = UIKit.NewButton(pageRoot, "BLUEPRINTS", UIKit.Blue, -1f, 0f, 36);
        UIKit.Anchor((RectTransform)blueprints.transform, 0.68f, 0.89f, 0.97f, 0.99f);
        blueprints.onClick.AddListener(OpenBlueprints);

        RectTransform list = UIKit.NewScrollList(pageRoot);
        UIKit.Anchor((RectTransform)list.parent, 0.03f, 0.03f, 0.97f, 0.85f);
        LootMaterial[] mats = LootSettings.Instance.allMaterials;
        if (mats == null) return;
        foreach (LootMaterial m in mats)
        {
            if (m == null) continue;
            RectTransform row = UIKit.NewHRow(list, 80f);
            Text name = UIKit.NewText(row, m.displayName, 44);
            name.color = m.color;
            UIKit.Size(name.transform, -1f, -1f, 1f);
            UIKit.Size(UIKit.NewText(row, Inventory.Count(m).ToString(), 44, TextAnchor.MiddleRight).transform, 300f, -1f);
        }
    }

    // Every blueprint of the game, grouped by item: Owned (green) or Locked (grey).
    void OpenBlueprints()
    {
        RectTransform body = OpenPopup("Blueprints", true, out RectTransform footer);
        foreach (ScriptableObject item in Progression.Items)
        {
            Text header = UIKit.NewText(body, item.name, 40);
            header.color = new Color(1f, 0.85f, 0.4f);
            UIKit.Size(header.transform, -1f, 60f);

            for (int tier = 1; tier <= 3; tier++)
            {
                Blueprint b = Progression.BlueprintFor(item, tier);
                if (b == null) continue;
                bool owned = Inventory.Owns(b);
                RectTransform row = UIKit.NewHRow(body, 56f);
                UIKit.Size(UIKit.NewText(row, "   " + b.DisplayName, 34).transform, -1f, -1f, 1f);
                Text status = UIKit.NewText(row, owned ? "Owned" : "Locked", 34, TextAnchor.MiddleRight);
                status.color = owned ? new Color(0.3f, 0.85f, 0.45f) : new Color(0.55f, 0.55f, 0.6f);
                UIKit.Size(status.transform, 200f, -1f);
            }
        }
        AddClose(footer, "CLOSE");
    }
}

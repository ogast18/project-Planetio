using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// HANGAR page (plain list version): HULL / TURRET / BASE items with one action button that opens the craft popup,
// and the LOADOUTS editor. A later step replaces BuildHangar with the 3D hangar.
public partial class MainMenu
{
    const int LoadoutsTab = 3;
    static readonly string[] HangarTabs = { "HULL", "TURRET", "BASE", "LOADOUTS" };

    int hangarTab;
    readonly List<ScriptableObject> built = new List<ScriptableObject>();

    void BuildHangar()
    {
        RectTransform bar = UIKit.NewHRow(pageRoot, 80f);
        UIKit.Anchor(bar, 0.03f, 0.88f, 0.97f, 0.98f);
        for (int i = 0; i < HangarTabs.Length; i++)
        {
            int index = i;
            Button b = UIKit.NewButton(bar, HangarTabs[i], i == hangarTab ? UIKit.Blue : UIKit.Grey, -1f, 80f, 36);
            b.onClick.AddListener(() => { hangarTab = index; Rebuild(); });
        }

        RectTransform list = UIKit.NewScrollList(pageRoot);
        UIKit.Anchor((RectTransform)list.parent, 0.03f, 0.03f, 0.97f, 0.85f);
        if (hangarTab == LoadoutsTab) BuildLoadoutRows(list);
        else BuildItemRows(list);
    }

    // ---- Items -------------------------------------------------------------------

    static bool InTab(ScriptableObject item, int tab) =>
        tab == 0 ? item is HullStats : tab == 1 ? item is TurretStats : item is BaseStats || item is BaseAttribute;

    void BuildItemRows(RectTransform list)
    {
        bool any = false;
        foreach (ScriptableObject item in Progression.Items)
        {
            if (!InTab(item, hangarTab)) continue;
            any = true;
            ScriptableObject it = item;
            int level = Progression.Level(item);
            bool isAttribute = item is BaseAttribute;

            sb.Clear();
            if (isAttribute) sb.Append(level < 1 ? "Locked" : "Unlocked");
            else if (level < 1) sb.Append("Not built");
            else
            {
                sb.Append('T').Append(Progression.Tier(item));
                if (!(item is BaseStats)) sb.Append(" · Lv ").Append(level);
            }

            RectTransform row = UIKit.NewHRow(list, 100f);
            UIKit.Size(UIKit.NewText(row, item.name, 38).transform, 420f, -1f);
            UIKit.Size(UIKit.NewText(row, sb.ToString(), 36).transform, -1f, -1f, 1f);

            Progression.Action action = Progression.NextAction(item);
            string label = action == Progression.Action.Build ? (isAttribute ? "UNLOCK" : "BUILD")
                         : action == Progression.Action.LevelUp ? "LEVEL UP"
                         : action == Progression.Action.TierUp ? "TIER UP" : "MAX";
            Button b = UIKit.NewButton(row, label, UIKit.Blue, 300f, 100f, 36);
            b.interactable = action != Progression.Action.Max;
            b.onClick.AddListener(() => OpenCraft(it, label));
        }

        if (!any)
        {
            Text none = UIKit.NewText(list, "Nothing here yet", 44, TextAnchor.MiddleCenter);
            UIKit.Size(none.transform, -1f, 120f);
        }
    }

    // ---- Craft popup -------------------------------------------------------------

    // Every requirement as "have/need", green when met. CRAFT only works when everything is met.
    void OpenCraft(ScriptableObject item, string actionLabel)
    {
        RectTransform body = OpenPopup(item.name + ": " + actionLabel, false, out RectTransform footer);

        Progression.Action action = Progression.NextAction(item);
        bool hasCost = Progression.GetCost(item, amounts);
        bool canCraft = hasCost && Progression.HasBlueprintForNext(item) && Progression.CanAfford(amounts);

        if (!hasCost) AddLine(body, "Not available yet");
        else
        {
            foreach (MaterialAmount m in amounts)
                AddLine(body, Requirement(m.material.displayName, m.amount, Inventory.Count(m.material)));

            Blueprint bp = action == Progression.Action.Build || action == Progression.Action.TierUp ? Progression.NextBlueprint(item, action) : null;
            if (bp != null) AddLine(body, Requirement("Blueprint " + bp.DisplayName, 1, Inventory.Owns(bp) ? 1 : 0));
        }

        Button craft = UIKit.NewButton(footer, "CRAFT", UIKit.Green, -1f, 90f);
        craft.interactable = canCraft;
        craft.onClick.AddListener(() =>
        {
            Progression.TryUpgrade(item);
            ClosePopup();
            Rebuild();
        });
        AddClose(footer, "CANCEL");
    }

    static void AddLine(RectTransform body, string text)
    {
        Text t = UIKit.NewText(body, text, 42, TextAnchor.MiddleCenter);
        UIKit.Size(t.transform, -1f, 70f);
    }

    // ---- Loadouts ----------------------------------------------------------------

    void BuildLoadoutRows(RectTransform list)
    {
        // Unlocked attributes, in registry order. Tapping toggles; at most BaseSlots() can be installed.
        built.Clear();
        foreach (ScriptableObject item in Progression.Items)
            if (item is BaseAttribute && Progression.Level(item) >= 1) built.Add(item);
        int slots = Progression.BaseSlots();

        for (int i = 0; i < Inventory.LoadoutCount; i++)
        {
            Inventory.LoadoutData lo = Inventory.Loadout(i);
            RectTransform row = UIKit.NewHRow(list, 100f);
            UIKit.Size(UIKit.NewText(row, (i + 1).ToString(), 44, TextAnchor.MiddleCenter).transform, 60f, -1f);

            Button hull = UIKit.NewButton(row, string.IsNullOrEmpty(lo.hull) ? "no hull" : lo.hull, UIKit.Blue, 300f, 100f, 30);
            hull.onClick.AddListener(() => CycleItem(lo, true));
            Button turret = UIKit.NewButton(row, string.IsNullOrEmpty(lo.turret) ? "no turret" : lo.turret, UIKit.Blue, 300f, 100f, 30);
            turret.onClick.AddListener(() => CycleItem(lo, false));

            if (built.Count == 0) UIKit.Size(UIKit.NewText(row, "No attributes unlocked", 30, TextAnchor.MiddleCenter).transform, -1f, -1f, 1f);
            foreach (ScriptableObject attr in built)
            {
                string id = attr.name;
                Button b = UIKit.NewButton(row, id, lo.attributes.Contains(id) ? UIKit.Green : UIKit.Grey, -1f, 100f, 28);
                b.onClick.AddListener(() => ToggleAttribute(lo, id));
            }
            UIKit.Size(UIKit.NewText(row, lo.attributes.Count + "/" + slots, 32, TextAnchor.MiddleCenter).transform, 90f, -1f);
        }
    }

    // Next built hull (or turret) in the registry order, wrapping around.
    void CycleItem(Inventory.LoadoutData lo, bool hull)
    {
        built.Clear();
        foreach (ScriptableObject item in Progression.Items)
            if ((hull ? item is HullStats : item is TurretStats) && Progression.Level(item) >= 1) built.Add(item);
        if (built.Count == 0) return;

        string current = hull ? lo.hull : lo.turret;
        int next = 0;
        for (int i = 0; i < built.Count; i++)
            if (built[i].name == current) { next = (i + 1) % built.Count; break; }

        if (hull) lo.hull = built[next].name;
        else lo.turret = built[next].name;
        Inventory.Save();
        Rebuild();
    }

    void ToggleAttribute(Inventory.LoadoutData lo, string id)
    {
        if (!lo.attributes.Remove(id))
        {
            if (lo.attributes.Count >= Progression.BaseSlots()) return;   // no free slot: the base tier decides how many
            lo.attributes.Add(id);
        }
        Inventory.Save();
        Rebuild();
    }
}

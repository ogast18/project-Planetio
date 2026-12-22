using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// HANGAR page: HULL / TURRET / BASE each have a live 3D preview on top (HangarPreview), an icon grid (3 per row)
// on the left and the selected item's stats with its action button on the right. LOADOUTS is the loadout editor.
// The page is rebuilt on every action; the 3D preview is one persistent object that is only told what to show.
public partial class MainMenu
{
    const int LoadoutsTab = 3;
    static readonly string NextOpen = "<color=#" + ColorUtility.ToHtmlStringRGB(UIKit.Blue) + ">";   // the next value of a stat is cyan
    static readonly string[] HangarTabs = { "HULL", "TURRET", "BASE", "LOADOUTS" };

    int hangarTab;
    readonly ScriptableObject[] picked = new ScriptableObject[3];   // the tapped item per 3D tab (null = the equipped one)
    readonly List<ScriptableObject> tabItems = new List<ScriptableObject>();
    readonly List<BaseAttribute> previewAttributes = new List<BaseAttribute>();
    readonly List<ScriptableObject> built = new List<ScriptableObject>();
    RectTransform gridContent;   // the icon grid's content from the last build (null once destroyed), to keep its scroll across rebuilds
    int gridTab = -1;            // the tab that grid belonged to

    void BuildHangar()
    {
        bool is3D = hangarTab != LoadoutsTab;

        // The old page is only deactivated until the end of the frame, so its grid can still be read. Another tab starts at the top.
        float scrollY = gridContent != null && gridTab == hangarTab ? gridContent.anchoredPosition.y : 0f;
        gridContent = null;

        RectTransform bar = UIKit.NewHRow(pageRoot, 80f);
        UIKit.Anchor(bar, 0.03f, 0.88f, 0.97f, 0.98f);
        for (int i = 0; i < HangarTabs.Length; i++)
        {
            int index = i;
            Button b = UIKit.NewButton(bar, HangarTabs[i], i == hangarTab ? UIKit.Blue : UIKit.Grey, -1f, 80f, 36);
            b.onClick.AddListener(() => { hangarTab = index; Rebuild(); });
        }

        if (!is3D)
        {
            RectTransform list = UIKit.NewScrollList(pageRoot);
            UIKit.Anchor((RectTransform)list.parent, 0.03f, 0.03f, 0.97f, 0.85f);
            BuildLoadoutRows(list);
            return;
        }

        // Which loadout the previews and EQUIP use.
        Button prev = UIKit.NewButton(bar, "<", UIKit.Grey, 80f, 80f, 40);
        prev.onClick.AddListener(() => ChangeLoadout(-1));
        UIKit.Size(UIKit.NewText(bar, "Loadout " + (Inventory.SelectedLoadout + 1), 30, TextAnchor.MiddleCenter, UIKit.TextRole.Label).transform, 220f, -1f);
        Button next = UIKit.NewButton(bar, ">", UIKit.Grey, 80f, 80f, 40);
        next.onClick.AddListener(() => ChangeLoadout(1));

        // The 3D camera fills this rect. Nothing opaque may be drawn over it (an overlay canvas is always on top).
        RectTransform area = UIKit.NewPanel(pageRoot, "Preview", Color.clear);
        UIKit.Anchor(area, 0.03f, 0.40f, 0.97f, 0.86f);
        preview.SetViewArea(area);

        tabItems.Clear();
        foreach (ScriptableObject item in Progression.Items)
            if (InTab(item, hangarTab)) tabItems.Add(item);
        ScriptableObject selected = Selected();

        FireButton fire = null;
        if (hangarTab == 1)
        {
            var go = new GameObject("FireButton", typeof(RectTransform), typeof(Image), typeof(FireButton));
            go.transform.SetParent(pageRoot, false);
            UIKit.Anchor((RectTransform)go.transform, 0.82f, 0.42f, 0.95f, 0.56f);
            go.GetComponent<Image>().sprite = UIKit.ButtonSprite();
            go.GetComponent<Image>().type = Image.Type.Sliced;
            TextMeshProUGUI label = UIKit.NewText(go.transform, "FIRE", 44, TextAnchor.MiddleCenter, UIKit.TextRole.Label);
            UIKit.Anchor(label.rectTransform, 0f, 0f, 1f, 1f);
            fire = go.GetComponent<FireButton>();
        }

        if (selected != null) ShowPreview(selected);
        preview.SetFireButton(fire);   // after ShowPreview: the turret exists by then

        // Icon grid, 3 per row.
        RectTransform grid = UIKit.NewScrollList(pageRoot);
        UIKit.Anchor((RectTransform)grid.parent, 0.03f, 0.02f, 0.55f, 0.38f);
        for (int i = 0; i < tabItems.Count; i += 3)
        {
            RectTransform row = UIKit.NewHRow(grid, 170f);
            int used = Mathf.Min(3, tabItems.Count - i);
            for (int c = 0; c < used; c++) AddCell(row, tabItems[i + c], tabItems[i + c] == selected);
            FillRow(row, used);
        }

        // Build the layout now, so the content has its real height before the old scroll position is put back.
        LayoutRebuilder.ForceRebuildLayoutImmediate(grid);
        float maxScroll = Mathf.Max(0f, grid.rect.height - ((RectTransform)grid.parent).rect.height);
        grid.anchoredPosition = new Vector2(grid.anchoredPosition.x, Mathf.Min(scrollY, maxScroll));
        gridContent = grid;
        gridTab = hangarTab;

        if (selected != null) BuildDetails(selected);
    }

    // The tapped item, else the one the loadout uses (hull / turret), else the first (the base).
    ScriptableObject Selected()
    {
        if (picked[hangarTab] != null) return picked[hangarTab];
        if (hangarTab < 2)
        {
            Inventory.LoadoutData lo = Inventory.Loadout(Inventory.SelectedLoadout);
            string id = hangarTab == 0 ? lo.hull : lo.turret;
            foreach (ScriptableObject item in tabItems)
                if (item.name == id) return item;
        }
        return tabItems.Count > 0 ? tabItems[0] : null;
    }

    void ChangeLoadout(int step)
    {
        Inventory.SelectedLoadout = (Inventory.SelectedLoadout + step + Inventory.LoadoutCount) % Inventory.LoadoutCount;
        Inventory.Save();
        Rebuild();
    }

    // ---- Items -------------------------------------------------------------------

    static bool InTab(ScriptableObject item, int tab) =>
        tab == 0 ? item is HullStats : tab == 1 ? item is TurretStats : item is BaseStats || item is BaseAttribute;

    static Sprite IconOf(ScriptableObject item)
    {
        switch (item)
        {
            case HullStats h: return h.icon;
            case TurretStats t: return t.icon;
            case BaseStats b: return b.icon;
            case BaseAttribute a: return a.icon;
            default: return null;
        }
    }

    // "T2 · Lv14", "T2" (base, attributes), "Not built", attributes "Locked".
    string ItemState(ScriptableObject item)
    {
        int level = Progression.Level(item);
        if (level < 1) return item is BaseAttribute ? "Locked" : "Not built";
        sb.Clear();
        sb.Append('T').Append(Progression.Tier(item));
        if (!(item is BaseStats || item is BaseAttribute)) sb.Append(" · Lv").Append(level);
        return sb.ToString();
    }

    // One grid cell: icon on top, name and state below. Tapping selects it.
    void AddCell(RectTransform row, ScriptableObject item, bool isSelected)
    {
        Button cell = UIKit.NewButton(row, "", isSelected ? UIKit.Blue : UIKit.Grey, -1f, 170f, 26);
        TMP_Text label = cell.GetComponentInChildren<TMP_Text>();
        UIKit.Anchor(label.rectTransform, 0f, 0f, 1f, 0.42f);
        label.text = item.name + "\n" + ItemState(item);
        cell.onClick.AddListener(() => { picked[hangarTab] = item; Rebuild(); });

        Image icon = AddIcon(cell.transform, item, Progression.Level(item) >= 1, 56);
        UIKit.Anchor(icon.rectTransform, 0.1f, 0.42f, 0.9f, 0.99f);
    }

    // The baked icon, or a coloured square with the first letter when there is none yet. Dimmed while not owned.
    static Image AddIcon(Transform parent, ScriptableObject item, bool owned, int letterSize)
    {
        var go = new GameObject("Icon", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.raycastTarget = false;
        image.preserveAspect = true;
        Sprite icon = IconOf(item);
        if (icon != null)
        {
            image.sprite = icon;
            image.color = owned ? Color.white : UIKit.TextDim;
        }
        else
        {
            image.color = Color.HSVToRGB((item.name[0] * 37 % 255) / 255f, 0.5f, owned ? 0.8f : 0.4f);
            TextMeshProUGUI letter = UIKit.NewText(go.transform, char.ToUpper(item.name[0]).ToString(), letterSize, TextAnchor.MiddleCenter, UIKit.TextRole.Value);
            UIKit.Anchor(letter.rectTransform, 0f, 0f, 1f, 1f);
        }
        return image;
    }

    // Tells the 3D preview what to show. A not built item is shown at level 1.
    void ShowPreview(ScriptableObject item)
    {
        Inventory.LoadoutData lo = Inventory.Loadout(Inventory.SelectedLoadout);
        int level = Mathf.Max(1, Progression.Level(item));

        if (item is HullStats hull)
        {
            TurretStats t = Progression.Loadout<TurretStats>(lo.turret, out int tl);
            preview.ShowHull(hull, level, t, tl);
        }
        else if (item is TurretStats turret)
        {
            HullStats h = Progression.Loadout<HullStats>(lo.hull, out int hl);
            preview.ShowTurret(h, hl, turret, level);
        }
        else
        {
            // The base shows the loadout's installed attributes; a tapped attribute is shown alone, so it can be seen.
            previewAttributes.Clear();
            if (item is BaseAttribute attribute) previewAttributes.Add(attribute);
            else
                foreach (string id in lo.attributes)
                {
                    BaseAttribute a = Progression.Loadout<BaseAttribute>(id, out _);
                    if (a != null && previewAttributes.Count < Progression.BaseSlots()) previewAttributes.Add(a);
                }
            preview.ShowBase(Progression.BaseSlots(), previewAttributes);   // slots = tier (at least 1)
        }
    }

    // ---- Selected item: stats and buttons ------------------------------------------

    void BuildDetails(ScriptableObject item)
    {
        RectTransform panel = UIKit.NewGlassPanel(pageRoot, "Details", true);
        UIKit.Anchor(panel, 0.57f, 0.02f, 0.97f, 0.38f);

        TextMeshProUGUI title = UIKit.NewText(panel, item.name + "   " + ItemState(item), 40, TextAnchor.MiddleLeft, UIKit.TextRole.Value);
        UIKit.Anchor(title.rectTransform, 0.03f, 0.8f, 0.97f, 0.98f);

        int level = Progression.Level(item);
        AppendStats(item, level);
        // The stats scroll inside their own box, so a long list never runs under the buttons.
        RectTransform statsList = UIKit.NewScrollList(panel, 0f);
        UIKit.Anchor((RectTransform)statsList.parent, 0.03f, 0.24f, 0.97f, 0.8f);
        TextMeshProUGUI stats = UIKit.NewText(statsList, sb.ToString(), 30, TextAnchor.UpperLeft);
        stats.color = UIKit.TextSoft;

        RectTransform buttons = UIKit.NewHRow(panel, 80f);
        UIKit.Anchor(buttons, 0.03f, 0.03f, 0.97f, 0.22f);

        Progression.Action action = Progression.NextAction(item);
        string label = action == Progression.Action.Build ? "BUILD"
                     : action == Progression.Action.LevelUp ? "LEVEL UP"
                     : action == Progression.Action.TierUp ? "TIER UP" : "MAX";
        Button act = UIKit.NewButton(buttons, label, action == Progression.Action.TierUp ? UIKit.Amber : UIKit.Blue, -1f, 80f, 32);
        act.interactable = action != Progression.Action.Max;
        act.onClick.AddListener(() => OpenCraft(item, label));

        // EQUIP puts a built hull / turret into the loadout being edited (< > on top).
        if (item is HullStats || item is TurretStats)
        {
            Inventory.LoadoutData lo = Inventory.Loadout(Inventory.SelectedLoadout);
            bool isHull = item is HullStats;
            bool equipped = (isHull ? lo.hull : lo.turret) == item.name;
            Button equip = UIKit.NewButton(buttons, equipped ? "EQUIPPED" : "EQUIP", UIKit.Green, 250f, 80f, 28);
            equip.interactable = level >= 1 && !equipped;
            equip.onClick.AddListener(() =>
            {
                if (isHull) lo.hull = item.name;
                else lo.turret = item.name;
                Inventory.Save();
                Rebuild();
            });
        }
        // An attribute is installed into (or taken out of) the same loadout; the base tier decides how many fit.
        else if (item is BaseAttribute)
        {
            Inventory.LoadoutData lo = Inventory.Loadout(Inventory.SelectedLoadout);
            string id = item.name;
            bool equipped = lo.attributes.Contains(id);
            bool full = !equipped && lo.attributes.Count >= Progression.BaseSlots();
            Button equip = UIKit.NewButton(buttons, equipped ? "UNEQUIP" : full ? "REPLACE" : "EQUIP", equipped ? UIKit.Grey : full ? UIKit.Amber : UIKit.Green, 250f, 80f, 28);
            equip.interactable = level >= 1;
            // No free slot: let the player pick which installed attribute to swap out.
            equip.onClick.AddListener(() => { if (full) OpenReplace(lo, item); else ToggleAttribute(lo, id); });
        }
    }

    // Lists what is installed; SWAP puts the new attribute in that one's place.
    void OpenReplace(Inventory.LoadoutData lo, ScriptableObject item)
    {
        RectTransform body = OpenPopup("Replace with " + item.name, false, out RectTransform footer);
        for (int i = 0; i < lo.attributes.Count; i++)
        {
            int index = i;
            BaseAttribute installed = Progression.Loadout<BaseAttribute>(lo.attributes[i], out _);
            RectTransform row = UIKit.NewHRow(body, 90f, 24f);
            if (installed != null) UIKit.Size(AddIcon(row, installed, true, 40).transform, 70f, 70f, 0f);
            TextMeshProUGUI name = UIKit.NewText(row, lo.attributes[i] + "  T" + (installed != null ? Progression.Tier(installed) : 0), 38, TextAnchor.MiddleLeft);
            name.color = UIKit.TextSoft;
            UIKit.Size(name.transform, -1f, -1f, 1f);
            Button swap = UIKit.NewButton(row, "SWAP", UIKit.Amber, 200f, 80f, 30);
            swap.onClick.AddListener(() =>
            {
                lo.attributes[index] = item.name;
                Inventory.Save();
                ClosePopup();
                Rebuild();
            });
        }
        AddClose(footer, "CANCEL");
    }

    // Fills sb with one line per stat: "HP 120 › 135" (only "HP 120" at max level, or when the item is not built:
    // then it shows what building gives, level 1).
    void AppendStats(ScriptableObject item, int level)
    {
        sb.Clear();
        int now = Mathf.Max(1, level);
        bool hasNext = level >= 1 && level < Progression.MaxLevel(item);

        if (item is HullStats hull)
        {
            HullStats.Resolved a = hull.AtLevel(now), b = hull.AtLevel(now + 1);
            Stat("HP", a.maxHealth, b.maxHealth, hasNext);
            Stat("Armor %", a.armorPercent, b.armorPercent, hasNext);
            Stat("Speed", a.maxSpeed, b.maxSpeed, hasNext);
            Stat("Acceleration", a.acceleration, b.acceleration, hasNext);
            Stat("Turn speed", a.turnSpeed, b.turnSpeed, hasNext);
        }
        else if (item is TurretStats turret)
        {
            TurretStats.Resolved a = turret.AtLevel(now), b = turret.AtLevel(now + 1);
            bool overTime = a.fireMode != FireMode.Projectile;   // beam and flame deal damage per second
            Stat(overTime ? "Damage/s" : "Damage", a.damage, b.damage, hasNext);
            if (!overTime) Stat("Fire rate /s", a.fireRate, b.fireRate, hasNext);
            Stat("Range", a.range, b.range, hasNext);
            Stat("Cone °", a.coneAngle, b.coneAngle, hasNext);
            if (a.pelletsPerShot > 1 || b.pelletsPerShot > 1) Stat("Pellets", a.pelletsPerShot, b.pelletsPerShot, hasNext);
            if (a.fireTime > 0f) Stat(turret.manualReload ? "Fuel capsule s" : "Firing time s", a.fireTime, b.fireTime, hasNext);
        }
        else if (item is BaseStats baseStats)
        {
            // The tier's own numbers; installed attributes come on top in the game.
            BaseStats.Resolved a = baseStats.AtTier(now), b = baseStats.AtTier(now + 1);
            Stat("HP", a.maxHealth, b.maxHealth, hasNext);
            Stat("Armor %", a.armorPercent, b.armorPercent, hasNext);
            Stat("Repair %/s", a.breakRegenPercentPerSecond, b.breakRegenPercentPerSecond, hasNext);
            Stat("Vehicle repair %/s", a.vehicleRepairPercentPerSecond, b.vehicleRepairPercentPerSecond, hasNext);
            Stat("Repair range", a.repairRange, b.repairRange, hasNext);
        }
        else if (item is BaseAttribute attribute)
        {
            // The numbers of the current tier (tier 1 while not built, to show what building gives).
            BaseAttribute.Tier t = attribute.At(Mathf.Max(1, Progression.Tier(attribute)));
            if (t != null)
            {
                if (t.armorBonus != 0f) sb.Append("Armor +").Append(t.armorBonus.ToString("0.#")).Append("%\n");
                if (!Mathf.Approximately(t.maxHealthMultiplier, 1f)) sb.Append("Max HP x").Append(t.maxHealthMultiplier.ToString("0.##")).Append('\n');
                if (t.breakRegenBonus != 0f) sb.Append("Repair +").Append(t.breakRegenBonus.ToString("0.#")).Append("%/s\n");
                if (t.vehicleRepairBonus != 0f) sb.Append("Vehicle repair +").Append(t.vehicleRepairBonus.ToString("0.#")).Append("%/s\n");
                if (t.repairRangeBonus != 0f) sb.Append("Repair range +").Append(t.repairRangeBonus.ToString("0.#")).Append('\n');
                if (!Mathf.Approximately(t.lootChanceMultiplier, 1f)) sb.Append("Loot chance x").Append(t.lootChanceMultiplier.ToString("0.##")).Append('\n');
            }
            sb.Append(attribute.description);
        }
    }

    // One stat line. The arrow is left out when the next level does not change it.
    void Stat(string label, float now, float after, bool hasNext)
    {
        sb.Append(label).Append(' ').Append(now.ToString("0.#"));
        if (hasNext && !Mathf.Approximately(now, after)) sb.Append(NextOpen).Append(" › ").Append(after.ToString("0.#")).Append("</color>");
        sb.Append('\n');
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
                AddRequirement(body, m.material.displayName, m.amount, Inventory.Count(m.material), m.material.icon);

            Blueprint bp = action == Progression.Action.Build || action == Progression.Action.TierUp ? Progression.NextBlueprint(item, action) : null;
            if (bp != null) AddRequirement(body, "Blueprint " + bp.DisplayName, 1, Inventory.Owns(bp) ? 1 : 0);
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
        TextMeshProUGUI t = UIKit.NewText(body, text, 42, TextAnchor.MiddleCenter);
        t.color = UIKit.TextSoft;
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
            UIKit.Size(UIKit.NewText(row, (i + 1).ToString(), 44, TextAnchor.MiddleCenter, UIKit.TextRole.Value).transform, 60f, -1f);

            Button hull = UIKit.NewButton(row, string.IsNullOrEmpty(lo.hull) ? "no hull" : lo.hull, UIKit.Blue, 300f, 100f, 30);
            hull.onClick.AddListener(() => CycleItem(lo, true));
            Button turret = UIKit.NewButton(row, string.IsNullOrEmpty(lo.turret) ? "no turret" : lo.turret, UIKit.Blue, 300f, 100f, 30);
            turret.onClick.AddListener(() => CycleItem(lo, false));

            if (built.Count == 0) UIKit.Size(UIKit.NewText(row, "No attributes unlocked", 30, TextAnchor.MiddleCenter, UIKit.TextRole.Label).transform, -1f, -1f, 1f);
            foreach (ScriptableObject attr in built)
            {
                string id = attr.name;
                Button b = UIKit.NewButton(row, id, lo.attributes.Contains(id) ? UIKit.Green : UIKit.Grey, -1f, 100f, 28);
                b.onClick.AddListener(() => ToggleAttribute(lo, id));
            }
            UIKit.Size(UIKit.NewText(row, lo.attributes.Count + "/" + slots, 32, TextAnchor.MiddleCenter, UIKit.TextRole.Value).transform, 90f, -1f);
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

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// HANGAR page: HULL / TURRET / BASE each have a live 3D preview on top (HangarPreview), an icon grid (3 per row)
// on the left and the selected item's stats with its action button on the right. BASE has no grid: only the base, and
// from it (ATTRIBUTES or a tap on the model) the slots view, a full page base with a square per attribute slot.
// LOADOUTS is the loadout editor.
// The page is rebuilt on every action; the 3D preview is one persistent object that is only told what to show.
public partial class MainMenu
{
    const int BaseTab = 2, LoadoutsTab = 3;
    const float SquareSize = 200f;   // a slot square; its caption and TIER UP button hang below it
    static readonly string NextOpen = "<color=#" + ColorUtility.ToHtmlStringRGB(UIKit.Blue) + ">";   // the next value of a stat is cyan
    static readonly string[] HangarTabs = { "HULL", "TURRET", "BASE", "LOADOUTS" };
    // Centre of each slot square, as fractions of the page: each on its slot's side of the base, so the lines do not cross.
    // Checked to fit down to a 21:9 screen.
    static readonly Vector2[] SlotSpots = { new Vector2(0.85f, 0.29f), new Vector2(0.15f, 0.55f), new Vector2(0.85f, 0.70f) };

    int hangarTab;
    readonly ScriptableObject[] picked = new ScriptableObject[3];   // the tapped item per 3D tab (null = the equipped one)
    readonly List<ScriptableObject> tabItems = new List<ScriptableObject>();
    readonly List<BaseAttribute> previewAttributes = new List<BaseAttribute>();
    readonly List<ScriptableObject> built = new List<ScriptableObject>();
    RectTransform gridContent;   // the icon grid's content from the last build (null once destroyed), to keep its scroll across rebuilds
    int gridTab = -1;            // the tab that grid belonged to
    bool slotsOpen;              // BASE tab: the slots view instead of the base view

    void BuildHangar()
    {
        bool is3D = hangarTab != LoadoutsTab;

        // The old page is only deactivated until the end of the frame, so its grid can still be read. Another tab starts at the top.
        float scrollY = gridContent != null && gridTab == hangarTab ? gridContent.anchoredPosition.y : 0f;
        gridContent = null;

        if (slotsOpen) { BuildSlots(); return; }   // only ever set on the BASE tab

        RectTransform bar = UIKit.NewHRow(pageRoot, 80f);
        UIKit.Anchor(bar, 0.03f, 0.88f, 0.97f, 0.98f);
        for (int i = 0; i < HangarTabs.Length; i++)
        {
            int index = i;
            Button b = UIKit.NewButton(bar, HangarTabs[i], i == hangarTab ? UIKit.Blue : UIKit.Grey, -1f, 80f, 36);
            b.onClick.AddListener(() => { hangarTab = index; Rebuild(); });
            if (index != LoadoutsTab && CanUpgradeInTab(index)) UpgradeArrow.Add(b.transform);
        }

        if (!is3D)
        {
            RectTransform list = UIKit.NewScrollList(pageRoot);
            UIKit.Anchor((RectTransform)list.parent, 0.03f, 0.03f, 0.97f, 0.85f);
            BuildLoadoutRows(list);
            return;
        }

        AddLoadoutSwitch(bar);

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

        if (hangarTab == BaseTab)   // one item, so no grid
        {
            if (selected != null) BuildDetails(selected);
            return;
        }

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

    // Which loadout the previews and EQUIP use.
    void AddLoadoutSwitch(RectTransform row)
    {
        Button prev = UIKit.NewButton(row, "<", UIKit.Grey, 80f, 80f, 40);
        prev.onClick.AddListener(() => ChangeLoadout(-1));
        UIKit.Size(UIKit.NewText(row, "Loadout " + (Inventory.SelectedLoadout + 1), 30, TextAnchor.MiddleCenter, UIKit.TextRole.Label).transform, 220f, -1f);
        Button next = UIKit.NewButton(row, ">", UIKit.Grey, 80f, 80f, 40);
        next.onClick.AddListener(() => ChangeLoadout(1));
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
        tab == 0 ? item is HullStats : tab == 1 ? item is TurretStats : item is BaseStats;

    // ---- What can be built or upgraded now (the amber arrows) ------------------------

    static bool CanUpgradeAnything()
    {
        foreach (ScriptableObject item in Progression.Items)
            if (Progression.CanUpgrade(item)) return true;
        return false;
    }

    // HULL, TURRET or BASE (not LOADOUTS). BASE counts its attributes too: they are reached through it.
    static bool CanUpgradeInTab(int tab)
    {
        if (tab == BaseTab && CanUpgradeAttribute(false)) return true;
        foreach (ScriptableObject item in Progression.Items)
            if (InTab(item, tab) && Progression.CanUpgrade(item)) return true;
        return false;
    }

    static bool CanUpgradeAttribute(bool unbuiltOnly)
    {
        foreach (ScriptableObject item in Progression.Items)
            if (item is BaseAttribute && (!unbuiltOnly || Progression.Level(item) < 1) && Progression.CanUpgrade(item)) return true;
        return false;
    }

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
    // It carries the arrow when the item can be built or upgraded now.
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
        if (Progression.CanUpgrade(item)) UpgradeArrow.AddToIcon(image);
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
            // The base shows the loadout's installed attributes, each in its own slot (null = empty slot).
            int slots = Progression.BaseSlots();   // = the tier (at least 1)
            previewAttributes.Clear();
            for (int i = 0; i < slots; i++) previewAttributes.Add(Progression.Loadout<BaseAttribute>(lo.AttributeAt(i), out _));
            preview.ShowBase(slots, previewAttributes, slotsOpen);
        }
    }

    // ---- Selected item: stats and buttons ------------------------------------------

    void BuildDetails(ScriptableObject item)
    {
        RectTransform panel = UIKit.NewGlassPanel(pageRoot, "Details", true);
        UIKit.Anchor(panel, item is BaseStats ? 0.03f : 0.57f, 0.02f, 0.97f, 0.38f);   // no grid beside the base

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
        if (Progression.CanUpgrade(item)) UpgradeArrow.Add(act.transform);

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
        else if (item is BaseStats)
        {
            int slots = Progression.BaseSlots();
            int filled = Inventory.Loadout(Inventory.SelectedLoadout).AttributeCount(slots);
            Button open = UIKit.NewButton(buttons, "ATTRIBUTES " + filled + "/" + slots, UIKit.Green, 440f, 80f, 30);
            open.onClick.AddListener(OpenSlots);
            if (CanUpgradeAttribute(false)) UpgradeArrow.Add(open.transform);
        }
    }

    // ---- Base slots view -----------------------------------------------------------

    // Also a tap on the 3D base (HangarPreview.Tapped), so it checks where the menu is.
    void OpenSlots()
    {
        if (page != PageHangar || hangarTab != BaseTab || popup != null || slotsOpen) return;
        slotsOpen = true;
        Rebuild();
    }

    // The base fills the page; a line goes from every slot on the model to its square.
    void BuildSlots()
    {
        RectTransform area = UIKit.NewPanel(pageRoot, "Preview", Color.clear);
        preview.SetViewArea(area);

        Button back = UIKit.NewButton(pageRoot, "BACK", UIKit.Grey, -1f, 80f, 36);
        UIKit.Anchor((RectTransform)back.transform, 0.03f, 0.88f, 0.15f, 0.98f);
        back.onClick.AddListener(Back);

        foreach (ScriptableObject item in Progression.Items)
        {
            if (!(item is BaseStats)) continue;
            ShowPreview(item);
            TextMeshProUGUI title = UIKit.NewText(pageRoot, item.name + "   " + ItemState(item), 52, TextAnchor.MiddleLeft, UIKit.TextRole.Title);
            UIKit.Anchor(title.rectTransform, 0.17f, 0.88f, 0.4f, 0.98f);   // not centred: the model's roof is there
            break;
        }

        RectTransform loadoutRow = UIKit.NewHRow(pageRoot, 80f);
        UIKit.Anchor(loadoutRow, 0.7f, 0.88f, 0.97f, 0.98f);
        loadoutRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.UpperRight;
        AddLoadoutSwitch(loadoutRow);

        // The lines move with the model, so they get their own canvas (the menu's is not rebatched). Before the squares = under them.
        var lines = (RectTransform)new GameObject("SlotLines", typeof(RectTransform), typeof(Canvas)).transform;
        lines.SetParent(pageRoot, false);
        UIKit.Anchor(lines, 0f, 0f, 1f, 1f);

        Inventory.LoadoutData lo = Inventory.Loadout(Inventory.SelectedLoadout);
        int slots = Mathf.Min(Progression.BaseSlots(), SlotSpots.Length);
        for (int i = 0; i < slots; i++)
        {
            int slot = i;
            Vector2 spot = SlotSpots[i];
            BaseAttribute a = Progression.Loadout<BaseAttribute>(lo.AttributeAt(i), out _);

            // Dark backing, so the outlined buttons read against the bright ground.
            float below = a == null ? 154f : 232f;
            PlaceAt(UIKit.NewPanel(pageRoot, "SlotBack", UIKit.Dark, true), spot, (104f - below) * 0.5f, 290f, 104f + below);

            Button square = UIKit.NewButton(pageRoot, a == null ? "+" : "", a == null ? UIKit.Grey : UIKit.Blue, SquareSize, SquareSize, 110);
            var squareRect = (RectTransform)square.transform;
            PlaceAt(squareRect, spot, 0f, SquareSize, SquareSize);
            square.onClick.AddListener(() => OpenSlotPicker(slot));
            SlotLine.Add(lines, preview, slot, squareRect);

            TextMeshProUGUI caption = UIKit.NewText(pageRoot, a == null ? "Slot " + (i + 1) : a.name + "  " + ItemState(a), 30, TextAnchor.MiddleCenter, UIKit.TextRole.Value);
            PlaceAt(caption.rectTransform, spot, -128f, 320f, 44f);

            if (a == null)
            {
                // Tapping the empty slot leads to the picker, where a new attribute can be built.
                if (CanUpgradeAttribute(true)) UpgradeArrow.Add(square.transform);
                continue;
            }
            UIKit.Anchor(AddIcon(square.transform, a, true, 90).rectTransform, 0.05f, 0.05f, 0.95f, 0.95f);
            bool max = Progression.NextAction(a) == Progression.Action.Max;
            Button up = UIKit.NewButton(pageRoot, max ? "MAX" : "TIER UP", UIKit.Amber, SquareSize, 72f, 30);
            PlaceAt((RectTransform)up.transform, spot, -192f, SquareSize, 72f);
            up.interactable = !max;
            up.onClick.AddListener(() => OpenCraft(a, "TIER UP"));
        }
    }

    // A fixed size rect around a point of the page, moved y reference pixels up from it.
    static void PlaceAt(RectTransform rt, Vector2 anchor, float y, float width, float height)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.sizeDelta = new Vector2(width, height);
        rt.anchoredPosition = new Vector2(0f, y);
    }

    // Unlocked attributes first, then the locked ones (tapping those builds them).
    void OpenSlotPicker(int slot)
    {
        Inventory.LoadoutData lo = Inventory.Loadout(Inventory.SelectedLoadout);
        RectTransform body = OpenPopup("Slot " + (slot + 1), true, out RectTransform footer);
        for (int pass = 0; pass < 2; pass++)
            foreach (ScriptableObject item in Progression.Items)
                if (item is BaseAttribute && (Progression.Level(item) >= 1) == (pass == 0)) AddPickerRow(body, lo, slot, item);

        if (lo.AttributeAt(slot) != null)
        {
            Button remove = UIKit.NewButton(footer, "REMOVE", UIKit.Red, -1f, 90f);
            remove.onClick.AddListener(() => ChangeSlots(() => lo.SetAttribute(slot, null)));
        }
        AddClose(footer, "CANCEL");
    }

    // The whole row is the button: icon, name and effects, and on the right what tapping does.
    void AddPickerRow(RectTransform body, Inventory.LoadoutData lo, int slot, ScriptableObject item)
    {
        bool unlocked = Progression.Level(item) >= 1;
        int at = unlocked ? lo.attributes.IndexOf(item.name) : -1;
        string state = !unlocked ? "BUILD" : at == slot ? "EQUIPPED" : at >= 0 ? "SLOT " + (at + 1) : "EQUIP";

        Button row = UIKit.NewButton(body, state, !unlocked ? UIKit.Grey : at == slot ? UIKit.Green : UIKit.Blue, -1f, 130f, 30);
        row.interactable = at != slot;
        TMP_Text label = row.GetComponentInChildren<TMP_Text>();
        label.alignment = TextAlignmentOptions.Right;
        UIKit.Anchor(label.rectTransform, 0.78f, 0f, 0.97f, 1f);

        UIKit.Anchor(AddIcon(row.transform, item, unlocked, 56).rectTransform, 0.015f, 0.08f, 0.13f, 0.92f);

        string title = item.name + "   " + ItemState(item);   // before AppendStats: both use sb
        AppendStats(item, Progression.Level(item));
        TextMeshProUGUI text = UIKit.NewText(row.transform, title + "\n" + sb.ToString().TrimEnd('\n').Replace("\n", "  ·  "), 32, TextAnchor.MiddleLeft);
        text.color = unlocked ? UIKit.TextSoft : UIKit.TextDim;
        text.enableAutoSizing = true;   // long effect texts shrink to stay inside the row
        text.fontSizeMin = 18f;
        text.fontSizeMax = 32f;
        UIKit.Anchor(text.rectTransform, 0.15f, 0.05f, 0.77f, 0.95f);

        string id = item.name;
        row.onClick.AddListener(() =>
        {
            if (!unlocked) OpenCraft(item, "BUILD", () => OpenSlotPicker(slot));   // back to the picker, to equip it
            else ChangeSlots(() =>
            {
                int from = lo.attributes.IndexOf(id);
                if (from >= 0) lo.SetAttribute(from, lo.AttributeAt(slot));   // installed elsewhere: the two swap
                lo.SetAttribute(slot, id);
            });
        });
    }

    // A change from the picker: apply, save, close, redraw.
    void ChangeSlots(System.Action change)
    {
        change();
        Inventory.Save();
        ClosePopup();
        Rebuild();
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
    void OpenCraft(ScriptableObject item, string actionLabel, System.Action crafted = null)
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
            bool done = Progression.TryUpgrade(item);
            ClosePopup();
            Rebuild();
            if (done) crafted?.Invoke();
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
            UIKit.Size(UIKit.NewText(row, lo.AttributeCount(slots) + "/" + slots, 32, TextAnchor.MiddleCenter, UIKit.TextRole.Value).transform, 90f, -1f);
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
        int at = lo.attributes.IndexOf(id);
        if (at >= 0) lo.SetAttribute(at, null);   // the others stay in their slots
        else
        {
            int free = 0;
            while (free < Progression.BaseSlots() && lo.AttributeAt(free) != null) free++;
            if (free >= Progression.BaseSlots()) return;   // no free slot: the base tier decides how many
            lo.SetAttribute(free, id);
        }
        Inventory.Save();
        Rebuild();
    }
}

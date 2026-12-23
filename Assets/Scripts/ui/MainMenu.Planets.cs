using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// PLANETS page: the 3D planets (PlanetView), the zoomed planet's side panel (level, ATTACK with the loadout picker,
// passive income) and settings behind the gear. The 3D view keeps the zoom and the selected level across rebuilds.
public partial class MainMenu
{
    PlanetDef planet;   // the zoomed planet (set while the side panel is built)

    void BuildPlanets()
    {
        PlanetDef[] all = LootSettings.Instance.planets;
        if (all == null || all.Length == 0)
        {
            planetView.Hide();
            TextMeshProUGUI none = UIKit.NewText(pageRoot, "No planet set up", 48, TextAnchor.MiddleCenter);
            none.color = UIKit.TextMuted;
            UIKit.Anchor(none.rectTransform, 0f, 0f, 1f, 1f);
            return;
        }

        // The 3D camera fills this rect (the whole page); everything built after it is drawn over it.
        RectTransform area = UIKit.NewPanel(pageRoot, "PlanetArea", Color.clear);
        if (planetView.Focus >= all.Length) planetView.Focus = -1;
        planetView.Show(area, all);

        Button settings = UIKit.NewButton(pageRoot, "", UIKit.Blue, -1f, 0f);
        UIKit.Anchor((RectTransform)settings.transform, 0.925f, 0.89f, 0.985f, 0.99f);
        var gear = (Image)settings.targetGraphic;
        gear.sprite = UIKit.GearSprite();
        gear.type = Image.Type.Simple;   // the button outline sprite is 9-sliced, the gear is not
        gear.preserveAspect = true;
        settings.onClick.AddListener(OpenSettings);

        if (planetView.Focus < 0)
        {
            TextMeshProUGUI hint = UIKit.NewText(pageRoot, "Tap a planet", 56, TextAnchor.MiddleLeft, UIKit.TextRole.Title);
            UIKit.Anchor(hint.rectTransform, 0.03f, 0.88f, 0.6f, 0.99f);
            return;
        }

        planet = all[planetView.Focus];
        Button back = UIKit.NewButton(pageRoot, "BACK", UIKit.Grey, -1f, 0f, 38);
        UIKit.Anchor((RectTransform)back.transform, 0.03f, 0.89f, 0.17f, 0.99f);
        back.onClick.AddListener(() => { planetView.Focus = -1; planetView.SelectedLevel = -1; Rebuild(); });

        // Side panel: it takes the touches, so a tap on it never reaches the 3D view behind.
        RectTransform panel = UIKit.NewGlassPanel(pageRoot, "Side", true);
        UIKit.Anchor(panel, 0.6f, 0.03f, 0.97f, 0.86f);
        RectTransform info = UIKit.NewVList(panel);
        UIKit.Anchor(info, 0.04f, 0.03f, 0.96f, 0.97f);
        UIKit.NewText(info, planet.displayName, 56, TextAnchor.MiddleLeft, UIKit.TextRole.Title);

        if (planet.levels == null || planet.levels.Length == 0)
        {
            UIKit.NewText(info, "No levels yet", 36).color = UIKit.TextMuted;
            return;
        }

        int sel = planetView.SelectedLevel;
        if (sel < 0 || sel >= planet.levels.Length) planetView.SelectedLevel = sel = DefaultLevel();
        LevelDef level = planet.levels[sel];
        bool unlocked = Campaign.IsUnlocked(planet, sel);
        bool done = Inventory.IsCompleted(level);

        sb.Clear();
        sb.Append(sel + 1).Append("  ").Append(level.displayName).Append('\n').Append(done ? "Completed" : unlocked ? "Available" : "Locked");
        UIKit.NewText(info, sb.ToString(), 40, TextAnchor.MiddleLeft, UIKit.TextRole.Value);

        sb.Clear();
        sb.Append("Enemies: HP ×").Append(level.enemyHealthMultiplier.ToString("0.##"))
          .Append(", damage ×").Append(level.enemyDamageMultiplier.ToString("0.##"))
          .Append(", count ×").Append(level.enemyCountMultiplier.ToString("0.##"));
        UIKit.NewText(info, sb.ToString(), 30).color = UIKit.TextMuted;

        // Income.
        if (Inventory.IsCaptured(planet))
        {
            TextMeshProUGUI captured = UIKit.NewText(info, "Captured", 40, TextAnchor.MiddleLeft, UIKit.TextRole.Label);
            captured.color = UIKit.Green;

            sb.Clear();
            sb.Append("Income: ");
            AppendAmounts(sb, planet.incomePerHour ?? new MaterialAmount[0], "/h");
            sb.Append("\n(stores up to ").Append(planet.incomeCapHours).Append(" h)");
            UIKit.NewText(info, sb.ToString(), 30).color = UIKit.TextSoft;

            int hours = Campaign.PendingIncome(planet, amounts);
            sb.Clear();
            sb.Append("Ready: ");
            AppendAmounts(sb, amounts, "");
            UIKit.NewText(info, sb.ToString(), 32).color = UIKit.TextSoft;

            Button claim = UIKit.NewButton(info, "CLAIM", UIKit.Green, -1f, 80f, 40);
            claim.interactable = hours > 0;
            claim.onClick.AddListener(() => { Campaign.Claim(planet); Rebuild(); });
        }
        else UIKit.NewText(info, "Win the last level to capture this planet. A captured planet makes materials for you every hour.", 28).color = UIKit.TextMuted;

        // ATTACK.
        Button attack = UIKit.NewButton(info, "ATTACK", UIKit.Red, -1f, 100f, 52);
        attack.interactable = unlocked;
        attack.onClick.AddListener(() => OpenLoadoutPicker(Inventory.SelectedLoadout));
    }

    // The first level that is open and not won yet, else the last one.
    int DefaultLevel()
    {
        for (int i = 0; i < planet.levels.Length; i++)
            if (Campaign.IsUnlocked(planet, i) && !Inventory.IsCompleted(planet.levels[i])) return i;
        return planet.levels.Length - 1;
    }

    // ---- Loadout picker ----------------------------------------------------------

    void OpenLoadoutPicker(int pick)
    {
        LevelDef level = planet.levels[planetView.SelectedLevel];
        RectTransform body = OpenPopup("Choose loadout", false, out RectTransform footer);
        for (int i = 0; i < Inventory.LoadoutCount; i++)
        {
            Button b = UIKit.NewButton(body, (i + 1) + ": " + Describe(Inventory.Loadout(i)), i == pick ? UIKit.Blue : UIKit.Grey, -1f, 90f, 34);
            int index = i;
            b.onClick.AddListener(() => OpenLoadoutPicker(index));
        }

        Button start = UIKit.NewButton(footer, "START", UIKit.Green, -1f, 90f);
        start.onClick.AddListener(() => Launch(level, pick));
        AddClose(footer, "CANCEL");
    }

    // "WheeledHull + Cannon + SpikeWall, ArmorPlate"
    string Describe(Inventory.LoadoutData lo)
    {
        sb.Clear();
        sb.Append(string.IsNullOrEmpty(lo.hull) ? "no hull" : lo.hull).Append(" + ").Append(string.IsNullOrEmpty(lo.turret) ? "no turret" : lo.turret);
        bool any = false;
        foreach (string id in lo.attributes)
        {
            if (string.IsNullOrEmpty(id)) continue;   // an empty slot
            sb.Append(any ? ", " : " + ").Append(id);
            any = true;
        }
        return sb.ToString();
    }

    void Launch(LevelDef level, int loadout)
    {
        GameSession.Planet = planet;
        GameSession.Level = level;
        GameSession.LoadoutIndex = loadout;
        Inventory.SelectedLoadout = loadout;
        Inventory.Save();
        SceneManager.LoadScene(level.sceneName);
    }

    // ---- Settings ----------------------------------------------------------------

    void OpenSettings()
    {
        RectTransform body = OpenPopup("Settings", true, out RectTransform footer);

        UIKit.AddSettingsRows(body, OpenSettings);

        Button reset = UIKit.NewButton(body, "RESET PROGRESS", UIKit.Red, -1f, 90f);
        reset.onClick.AddListener(OpenResetConfirm);

        AddClose(footer, "CLOSE");
    }

    void OpenResetConfirm()
    {
        RectTransform body = OpenPopup("Reset progress?", false, out RectTransform footer);
        TextMeshProUGUI t = UIKit.NewText(body, "This deletes all materials, blueprints, upgrades and level progress. It cannot be undone.", 40, TextAnchor.MiddleCenter);
        t.color = UIKit.TextSoft;
        UIKit.Size(t.transform, -1f, 200f);

        Button yes = UIKit.NewButton(footer, "YES, DELETE", UIKit.Red, -1f, 90f);
        yes.onClick.AddListener(() =>
        {
            Inventory.ResetProgress();
            planetView.SelectedLevel = -1;
            ClosePopup();
            Rebuild();
        });
        AddClose(footer, "CANCEL");
    }
}

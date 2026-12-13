using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// PLANETS page: the planet, its levels, ATTACK (loadout picker), passive income, settings.
public partial class MainMenu
{
    PlanetDef planet;
    int selLevel = -1;

    void BuildPlanets()
    {
        // shortcut: the demo has one planet, so the first one is shown. A planet switcher comes with the 3D planet view.
        PlanetDef[] all = LootSettings.Instance.planets;
        planet = all != null && all.Length > 0 ? all[0] : null;
        if (planet == null || planet.levels == null || planet.levels.Length == 0)
        {
            Text none = UIKit.NewText(pageRoot, "No planet set up", 48, TextAnchor.MiddleCenter);
            UIKit.Anchor(none.rectTransform, 0f, 0f, 1f, 1f);
            return;
        }

        if (selLevel < 0 || selLevel >= planet.levels.Length || !Campaign.IsUnlocked(planet, selLevel)) selLevel = DefaultLevel();

        Text title = UIKit.NewText(pageRoot, planet.displayName, 64);
        UIKit.Anchor(title.rectTransform, 0.03f, 0.88f, 0.6f, 0.99f);

        Button settings = UIKit.NewButton(pageRoot, "SETTINGS", UIKit.Grey, -1f, 0f, 34);
        UIKit.Anchor((RectTransform)settings.transform, 0.78f, 0.89f, 0.97f, 0.99f);
        settings.onClick.AddListener(OpenSettings);

        // Levels.
        RectTransform list = UIKit.NewScrollList(pageRoot);
        UIKit.Anchor((RectTransform)list.parent, 0.03f, 0.17f, 0.55f, 0.86f);
        for (int i = 0; i < planet.levels.Length; i++)
        {
            LevelDef level = planet.levels[i];
            bool unlocked = Campaign.IsUnlocked(planet, i);
            bool done = Inventory.IsCompleted(level);
            sb.Clear();
            if (i == selLevel) sb.Append("> ");
            sb.Append(i + 1).Append("  ").Append(level.displayName).Append("   ")
              .Append(done ? "Completed" : unlocked ? "Available" : "Locked");

            Button b = UIKit.NewButton(list, sb.ToString(), done ? UIKit.Green : unlocked ? UIKit.Blue : UIKit.Grey, -1f, 110f, 38);
            b.interactable = unlocked;
            int index = i;
            b.onClick.AddListener(() => { selLevel = index; Rebuild(); });
        }

        // Income.
        RectTransform panel = UIKit.NewPanel(pageRoot, "Income", UIKit.Dark * 1.4f);
        UIKit.Anchor(panel, 0.58f, 0.17f, 0.97f, 0.86f);
        RectTransform info = UIKit.NewVList(panel);
        UIKit.Anchor(info, 0.04f, 0.04f, 0.96f, 0.96f);
        if (Inventory.IsCaptured(planet))
        {
            Text captured = UIKit.NewText(info, "Captured", 44);
            captured.color = new Color(0.45f, 1f, 0.55f);

            sb.Clear();
            sb.Append("Income: ");
            AppendAmounts(sb, planet.incomePerHour ?? new MaterialAmount[0], "/h");
            sb.Append("\n(stores up to ").Append(planet.incomeCapHours).Append(" h)");
            UIKit.NewText(info, sb.ToString(), 34);

            int hours = Campaign.PendingIncome(planet, amounts);
            sb.Clear();
            sb.Append("Ready: ");
            AppendAmounts(sb, amounts, "");
            UIKit.NewText(info, sb.ToString(), 36);

            Button claim = UIKit.NewButton(info, "CLAIM", UIKit.Green, -1f, 100f, 44);
            claim.interactable = hours > 0;
            claim.onClick.AddListener(() => { Campaign.Claim(planet); Rebuild(); });
        }
        else UIKit.NewText(info, "Win the last level to capture this planet. A captured planet makes materials for you every hour.", 36);

        // ATTACK.
        Button attack = UIKit.NewButton(pageRoot, "ATTACK", UIKit.Red, -1f, 0f, 56);
        UIKit.Anchor((RectTransform)attack.transform, 0.03f, 0.03f, 0.35f, 0.14f);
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
        LevelDef level = planet.levels[selLevel];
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
        for (int i = 0; i < lo.attributes.Count; i++) sb.Append(i == 0 ? " + " : ", ").Append(lo.attributes[i]);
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
        RectTransform body = OpenPopup("Settings", false, out RectTransform footer);

        Text fps = UIKit.NewText(body, "Target FPS", 40, TextAnchor.MiddleCenter);
        UIKit.Size(fps.transform, -1f, 60f);
        RectTransform row = UIKit.NewHRow(body, 90f);
        foreach (int value in new[] { 60, 120 })
        {
            int v = value;
            Button b = UIKit.NewButton(row, v + " FPS", PerformanceSettings.TargetFps == v ? UIKit.Blue : UIKit.Grey, -1f, 90f);
            b.onClick.AddListener(() => { PerformanceSettings.TargetFps = v; OpenSettings(); });
        }

        Button reset = UIKit.NewButton(body, "RESET PROGRESS", UIKit.Red, -1f, 90f);
        reset.onClick.AddListener(OpenResetConfirm);

        AddClose(footer, "CLOSE");
    }

    void OpenResetConfirm()
    {
        RectTransform body = OpenPopup("Reset progress?", false, out RectTransform footer);
        Text t = UIKit.NewText(body, "This deletes all materials, blueprints, upgrades and level progress. It cannot be undone.", 40, TextAnchor.MiddleCenter);
        UIKit.Size(t.transform, -1f, 200f);

        Button yes = UIKit.NewButton(footer, "YES, DELETE", UIKit.Red, -1f, 90f);
        yes.onClick.AddListener(() =>
        {
            Inventory.ResetProgress();
            selLevel = -1;
            ClosePopup();
            Rebuild();
        });
        AddClose(footer, "CANCEL");
    }
}

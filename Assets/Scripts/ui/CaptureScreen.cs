using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// The end screen for capturing a planet (GameManager shows it instead of the VICTORY box, once per planet):
// the live 3D planet with its finished route on the left, what the planet now gives and CONTINUE on the right.
// Built in code, once. Everything it makes belongs to the battle scene, so leaving the scene removes it.
public static class CaptureScreen
{
    public static void Show(RectTransform canvasRoot, PlanetDef planet, string loot, UnityAction onContinue)
    {
        // The planet covers the whole screen, so the battle is not rendered behind it and its HUDs are hidden.
        Camera battleCamera = Camera.main;
        if (battleCamera != null) battleCamera.enabled = false;
        Canvas own = canvasRoot.GetComponentInParent<Canvas>().rootCanvas;
        foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (c != own && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay) c.enabled = false;

        RectTransform screen = UIKit.NewPanel(canvasRoot, "CaptureScreen", Color.clear);
        var view = new GameObject("CapturedPlanet").AddComponent<PlanetView>();
        view.Focus = 0;
        view.SelectedLevel = planet.levels.Length - 1;
        view.Show(screen, new[] { planet });

        // After the view, so the panel is drawn over its tap catcher.
        RectTransform panel = UIKit.NewGlassPanel(UIKit.NewSafeArea(screen), "Box", true);
        UIKit.Anchor(panel, 0.56f, 0.06f, 0.97f, 0.94f);
        panel.gameObject.AddComponent<UIAnim>();

        RectTransform list = UIKit.NewVList(panel, 8f);
        var group = list.GetComponent<VerticalLayoutGroup>();
        group.padding = new RectOffset(48, 48, 32, 32);
        group.childAlignment = TextAnchor.MiddleCenter;

        Line(list, "PLANET CAPTURED", 72, UIKit.TextRole.Title, UIKit.Green, 90f);
        Line(list, planet.displayName + " is under your control", 34, UIKit.TextRole.Body, UIKit.TextSoft, 46f);
        AddIncome(list, planet);
        Separator(list);
        Line(list, loot.Replace(" \u00b7 ", "\n"), 30, UIKit.TextRole.Value, UIKit.TextSoft, 110f);   // blueprints on their own line

        PlanetDef[] all = LootSettings.Instance.planets;
        if (all != null && all.Length > 0 && all[all.Length - 1] == planet)
        {
            Separator(list);
            Line(list, "DEMO COMPLETE", 40, UIKit.TextRole.Label, UIKit.Blue, 52f);
            Line(list, "You finished the Planetio demo. Thank you for playing!", 28, UIKit.TextRole.Body, UIKit.TextSoft, 40f);
        }

        Gap(list, 16f);
        UIKit.NewButton(list, "CONTINUE", UIKit.Blue, -1f, 100f, 48).onClick.AddListener(onContinue);
    }

    // What the planet produces from now on. Left out when it produces nothing.
    static void AddIncome(Transform list, PlanetDef planet)
    {
        if (planet.incomePerHour == null) return;
        bool any = false;
        foreach (MaterialAmount m in planet.incomePerHour)
        {
            if (m.material == null) continue;
            if (!any)
            {
                any = true;
                Gap(list, 8f);
                Line(list, "Passive income", 28, UIKit.TextRole.Label, UIKit.TextMuted, 38f);
            }

            RectTransform row = UIKit.NewHRow(list, 52f, 18f);
            row.GetComponent<LayoutElement>().flexibleHeight = 0f;   // or the rows would take all the spare height
            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            icon.transform.SetParent(row, false);
            icon.sprite = m.material.icon;
            icon.color = m.material.icon != null ? Color.white : m.material.color;   // no icon: a square of its colour
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            UIKit.Size(icon.transform, 52f, 52f);

            TextMeshProUGUI name = UIKit.NewText(row, m.material.displayName, 34, TextAnchor.MiddleLeft, UIKit.TextRole.Body, false);
            UIKit.Size(name.transform, -1f, 52f, 1f);
            UIKit.NewText(row, "+" + m.amount + " / h", 36, TextAnchor.MiddleRight, UIKit.TextRole.Value, false);
        }
        if (any)
            Line(list, "Collect it on the PLANETS page. It stores up to " + (int)planet.incomeCapHours + " h.",
                 24, UIKit.TextRole.Body, UIKit.TextMuted, 40f);
    }

    // A centred line of the given height. Long text wraps, then shrinks until it fits.
    static void Line(Transform list, string content, int size, UIKit.TextRole role, Color color, float height)
    {
        TextMeshProUGUI t = UIKit.NewText(list, content, size, TextAnchor.MiddleCenter, role);
        t.color = color;
        t.enableAutoSizing = true;
        t.fontSizeMin = size * 0.6f;
        t.fontSizeMax = size;
        UIKit.Size(t.transform, -1f, height);
    }

    static void Separator(Transform list)
    {
        Gap(list, 6f);
        UIKit.Size(UIKit.NewPanel(list, "Separator", UIKit.Line), -1f, 2f);
        Gap(list, 6f);
    }

    static void Gap(Transform list, float height)
    {
        var go = new GameObject("Gap", typeof(RectTransform));
        go.transform.SetParent(list, false);
        UIKit.Size(go.transform, -1f, height);
    }
}

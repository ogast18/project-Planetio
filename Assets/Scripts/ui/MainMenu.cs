using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The main menu. Put it on one empty object in the Menu scene (with a camera and a light); it builds its own UI.
// Three bottom tabs: HANGAR, PLANETS (default), STORAGE. Each page lives in its own part of this class
// (MainMenu.Planets.cs, MainMenu.Hangar.cs, MainMenu.Storage.cs) so a later step can replace one page's body.
// A page is rebuilt from scratch on every action or tab change, never per frame.
// The Android Back button (Escape) steps back: popup, zoomed planet, other tab, then asks to quit.
public partial class MainMenu : MonoBehaviour
{
    const int PageHangar = 0, PagePlanets = 1, PageStorage = 2;
    static readonly string[] PageNames = { "HANGAR", "PLANETS", "STORAGE" };

    RectTransform canvasRoot, pageRoot;
    Button[] tabs;
    int page = PagePlanets;
    GameObject popup;
    HangarPreview preview;   // the 3D view of the hangar pages; lives on this same object
    PlanetView planetView;   // the 3D view of the planets page; same

    // Reused by the pages (menu code runs on clicks only, but there is no reason to keep allocating).
    readonly StringBuilder sb = new StringBuilder();
    readonly List<MaterialAmount> amounts = new List<MaterialAmount>();

    void Start()
    {
        Time.timeScale = 1f;
        UIKit.EnsureEventSystem();
        Audio.PlayMusic(SoundBank.Instance.musicMenu);

        preview = GetComponent<HangarPreview>();
        if (preview == null) preview = gameObject.AddComponent<HangarPreview>();   // without its assets it only logs an error

        planetView = GetComponent<PlanetView>();
        if (planetView == null) planetView = gameObject.AddComponent<PlanetView>();   // without its material it falls back to the pipeline default
        planetView.Changed = Rebuild;

        // The menu camera paints the background. A full-screen UI panel would be drawn OVER the hangar's 3D view
        // (an overlay canvas always is), so the plain colour comes from the camera instead.
        Camera menuCamera = Camera.main;
        if (menuCamera != null)
        {
            menuCamera.clearFlags = CameraClearFlags.SolidColor;
            menuCamera.backgroundColor = UIKit.Void;
        }

        canvasRoot = UIKit.NewCanvas("MenuUI", transform, 0);
        RectTransform safe = UIKit.NewSafeArea(canvasRoot);

        RectTransform bar = UIKit.NewHRow(safe, 100f);
        UIKit.Anchor(bar, 0f, 0f, 1f, 0.11f);
        tabs = new Button[PageNames.Length];
        for (int i = 0; i < tabs.Length; i++)
        {
            int index = i;
            tabs[i] = UIKit.NewButton(bar, PageNames[i], UIKit.Grey, -1f, 100f, 44);
            tabs[i].onClick.AddListener(() => Show(index));
        }

        pageRoot = UIKit.NewPanel(safe, "Page", Color.clear);
        UIKit.Anchor(pageRoot, 0f, 0.11f, 1f, 1f);

        Show(PagePlanets);
    }

    void Update()
    {
        // The Input System reports the Android Back button as Escape.
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) Back();
    }

    void Back()
    {
        if (popup != null) ClosePopup();
        else if (page != PagePlanets) Show(PagePlanets);
        else if (planetView.Focus >= 0)
        {
            planetView.Focus = -1;
            planetView.SelectedLevel = -1;
            Rebuild();
        }
        else OpenQuitConfirm();
    }

    void OpenQuitConfirm()
    {
        OpenPopup("Quit game?", false, out RectTransform footer);
        AddClose(footer, "CANCEL");
        Button quit = UIKit.NewButton(footer, "QUIT", UIKit.Red, -1f, 90f);
        quit.onClick.AddListener(Application.Quit);   // Inventory saves on every change, so nothing is lost
    }

    void Show(int newPage)
    {
        page = newPage;
        Rebuild();
    }

    void Rebuild()
    {
        for (int i = 0; i < tabs.Length; i++) UIKit.SetColor(tabs[i], i == page ? UIKit.Blue : UIKit.Grey);

        for (int i = pageRoot.childCount - 1; i >= 0; i--)
        {
            GameObject child = pageRoot.GetChild(i).gameObject;
            child.SetActive(false);      // Destroy waits for the end of the frame
            Destroy(child);
        }

        if (page != PageHangar || hangarTab == LoadoutsTab) preview.Hide();   // the 3D hangar pages show it again
        if (page != PagePlanets) planetView.Hide();                           // the planets page shows it again

        if (page == PageHangar) BuildHangar();
        else if (page == PageStorage) BuildStorage();
        else BuildPlanets();
    }

    // ---- Popups ------------------------------------------------------------------

    // A dimmed full-screen layer with a box: title, a body (a list, or a scrolling list) and a footer row for buttons.
    // Only one popup exists; opening another replaces it.
    RectTransform OpenPopup(string title, bool scroll, out RectTransform footer)
    {
        ClosePopup();
        RectTransform dim = UIKit.NewPanel(canvasRoot, "Popup", UIKit.Dim, true);
        popup = dim.gameObject;

        RectTransform box = UIKit.NewGlassPanel(dim, "Box", true);
        UIKit.Anchor(box, 0.2f, 0.1f, 0.8f, 0.9f);
        box.gameObject.AddComponent<UIAnim>();

        TextMeshProUGUI t = UIKit.NewText(box, title, 52, TextAnchor.MiddleCenter, UIKit.TextRole.Title);
        UIKit.Anchor(t.rectTransform, 0.03f, 0.86f, 0.97f, 0.98f);

        RectTransform body = scroll ? UIKit.NewScrollList(box) : UIKit.NewVList(box);
        UIKit.Anchor(scroll ? (RectTransform)body.parent : body, 0.03f, 0.17f, 0.97f, 0.84f);

        footer = UIKit.NewHRow(box, 90f);
        UIKit.Anchor(footer, 0.03f, 0.03f, 0.97f, 0.15f);
        return body;
    }

    void ClosePopup()
    {
        if (popup == null) return;
        popup.SetActive(false);
        Destroy(popup);
        popup = null;
    }

    // A footer button that closes the popup.
    void AddClose(RectTransform footer, string label)
    {
        Button b = UIKit.NewButton(footer, label, UIKit.Grey, -1f, 90f);
        b.onClick.AddListener(ClosePopup);
    }

    // "Scrap   10/100" (have/need): the name in soft text, the amounts green when have >= need, coral when not.
    static void AddRequirement(RectTransform body, string label, int need, int have, Sprite icon = null)
    {
        RectTransform row = UIKit.NewHRow(body, 70f, 24f);
        TextMeshProUGUI name = UIKit.NewText(row, label, 42, TextAnchor.MiddleRight);
        name.color = UIKit.TextSoft;
        UIKit.Size(name.transform, -1f, -1f, 1f);
        // The icon sits between the right-aligned name and the amount, so it stays next to both.
        if (icon != null)
        {
            var img = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(row, false);
            img.sprite = icon;          // full-colour art: keep the Image white
            img.preserveAspect = true;
            img.raycastTarget = false;
            UIKit.Size(img.transform, 56f, 56f, 0f);
        }
        TextMeshProUGUI amount = UIKit.NewText(row, have + "/" + need, 42, TextAnchor.MiddleLeft, UIKit.TextRole.Value);
        amount.color = have >= need ? UIKit.Green : UIKit.Red;
        UIKit.Size(amount.transform, -1f, -1f, 1f);
    }

    // "Scrap 3, Alloy 1" (suffix after each amount, e.g. "/h").
    static void AppendAmounts(StringBuilder s, IList<MaterialAmount> list, string suffix)
    {
        bool any = false;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].material == null) continue;
            if (any) s.Append(", ");
            s.Append(list[i].material.displayName).Append(' ').Append(list[i].amount).Append(suffix);
            any = true;
        }
        if (!any) s.Append("nothing");
    }
}

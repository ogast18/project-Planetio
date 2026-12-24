using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// The main menu. Put it on one empty object in the Menu scene (with a camera and a light); it builds its own UI.
// Three bottom tabs: HANGAR, PLANETS (default), STORAGE. Each page lives in its own part of this class
// (MainMenu.Planets.cs, MainMenu.Hangar.cs, MainMenu.Storage.cs) so a later step can replace one page's body.
// A page is rebuilt from scratch on every action or tab change, never per frame.
// The Android Back button (Escape) steps back: popup, base slots view, other tab, zoomed planet, then asks to quit.
// A horizontal swipe changes the page (HANGAR | PLANETS | STORAGE); the new page slides in from its side.
public partial class MainMenu : MonoBehaviour
{
    const int PageHangar = 0, PagePlanets = 1, PageStorage = 2;
    const float SwipeFraction = 0.12f;   // of the screen width: how far a finger must travel sideways to count as a swipe
    const float SlideFraction = 0.25f;   // of the page width: where a new page starts before it slides to place
    const float SlideSharpness = 14f;    // higher = the slide settles faster
    static readonly string[] PageNames = { "HANGAR", "PLANETS", "STORAGE" };

    RectTransform canvasRoot, pageRoot;
    Button[] tabs;
    GameObject hangarArrow;   // on the HANGAR tab: something in the hangar can be built or upgraded
    int page = PagePlanets;
    GameObject popup;
    HangarPreview preview;   // the 3D view of the hangar pages; lives on this same object
    PlanetView planetView;   // the 3D view of the planets page; same
    Vector2 swipeStart;
    bool swipeArmed;
    float slide;             // current sideways offset of the page, eases to 0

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
        preview.Tapped = OpenSlots;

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
            menuCamera.cullingMask = 0;   // it only paints: the hangar's land stands where this camera could see it
            menuCamera.GetUniversalAdditionalCameraData().renderPostProcessing = false;   // or the hangar's grading tints the menu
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
        hangarArrow = UpgradeArrow.Add(tabs[PageHangar].transform);   // the bar stays, so Rebuild only switches it

        pageRoot = UIKit.NewPanel(safe, "Page", Color.clear);
        UIKit.Anchor(pageRoot, 0f, 0.11f, 1f, 1f);

        Show(PagePlanets);
    }

    void Update()
    {
        // The Input System reports the Android Back button as Escape.
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) Back();

        UpdateSwipe();

        if (slide != 0f)
        {
            slide = Mathf.Lerp(slide, 0f, 1f - Mathf.Exp(-SlideSharpness * Time.unscaledDeltaTime));
            if (Mathf.Abs(slide) < 0.5f) slide = 0f;
            pageRoot.anchoredPosition = new Vector2(slide, 0f);
        }
    }

    // Changes the page as soon as the finger has gone far enough, without waiting for release: the old page's
    // buttons are destroyed by Rebuild, so letting go over them cannot click anything.
    void UpdateSwipe()
    {
        Pointer ptr = Pointer.current;
        if (ptr == null) return;

        if (ptr.press.wasPressedThisFrame)
        {
            swipeStart = ptr.position.ReadValue();
            // The hangar's 3D view uses horizontal drags to turn the model.
            swipeArmed = popup == null && !preview.InView(swipeStart);
        }
        else if (!ptr.press.isPressed) swipeArmed = false;
        else if (swipeArmed)
        {
            Vector2 d = ptr.position.ReadValue() - swipeStart;
            if (Mathf.Abs(d.x) > SwipeFraction * Screen.width && Mathf.Abs(d.x) > 1.5f * Mathf.Abs(d.y))
            {
                swipeArmed = false;
                int target = page + (d.x < 0f ? 1 : -1);
                if (target >= PageHangar && target <= PageStorage) Show(target);
            }
        }
    }

    void Back()
    {
        if (popup != null) ClosePopup();
        else if (slotsOpen)
        {
            slotsOpen = false;
            Rebuild();
        }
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
        if (newPage != page)
        {
            slotsOpen = false;
            // The new page comes in from the side it lies on.
            slide = Mathf.Sign(newPage - page) * pageRoot.rect.width * SlideFraction;
            pageRoot.anchoredPosition = new Vector2(slide, 0f);
        }
        page = newPage;
        Rebuild();
    }

    void Rebuild()
    {
        for (int i = 0; i < tabs.Length; i++) UIKit.SetColor(tabs[i], i == page ? UIKit.Blue : UIKit.Grey);
        hangarArrow.SetActive(CanUpgradeAnything());   // crafting and claimed income both end up here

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

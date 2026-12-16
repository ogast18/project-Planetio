using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Gear in the top-left corner of the round. Tap it to freeze the game and open a box with the settings and RESUME.
// The Android Back button (Escape) pauses, resumes, or on the end screen acts like CONTINUE.
// RETREAT (with a confirm step) leaves the round for the menu. Leaving the app (home, a call) pauses the round.
// Made by GameManager. Its canvas is built once; only the box contents are rebuilt when a setting changes.
public class PauseMenu : MonoBehaviour
{
    GameObject gear, layer;
    RectTransform box;
    float savedTimeScale = 1f;
    bool paused, gearVisible = true, confirmRetreat;

    void Awake()
    {
        // 95: above the sticks, BasePlacement and the other HUDs (90), below GameManager's end screen (100).
        RectTransform root = UIKit.NewCanvas("PauseCanvas", transform, 95);
        RectTransform safe = UIKit.NewSafeArea(root);   // keeps the gear off notches and rounded corners

        Button gearButton = UIKit.NewButton(safe, "", UIKit.Blue, 110f, 110f);
        gear = gearButton.gameObject;
        var rt = (RectTransform)gear.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(28f, -28f);
        rt.sizeDelta = new Vector2(110f, 110f);
        var image = (Image)gearButton.targetGraphic;
        image.sprite = UIKit.GearSprite();
        image.type = Image.Type.Simple;   // the button outline sprite is 9-sliced, the gear is not
        image.preserveAspect = true;
        gearButton.onClick.AddListener(Pause);

        // The dim layer takes every touch, so nothing behind the box (sticks, fire button) is used while paused.
        RectTransform dim = UIKit.NewPanel(root, "PauseLayer", UIKit.Dim, true);
        layer = dim.gameObject;
        box = UIKit.NewGlassPanel(dim, "Box", true);
        UIKit.Anchor(box, 0.3f, 0.05f, 0.7f, 0.95f);
        box.gameObject.AddComponent<UIAnim>();
        layer.SetActive(false);

        UIKit.EnsureEventSystem();
    }

    void Update()
    {
        // The Input System reports the Android Back button as Escape.
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) Back();

        // Only SetActive when the state changes. The round ending closes the box without touching timeScale,
        // because GameManager's end screen owns it from then on.
        bool playing = GameManager.Instance == null || GameManager.Instance.Current == GameManager.State.Playing;
        if (playing == gearVisible) return;
        gearVisible = playing;
        gear.SetActive(playing);
        if (!playing)
        {
            paused = false;
            layer.SetActive(false);
        }
    }

    void Back()
    {
        if (!gearVisible)
        {
            if (GameManager.Instance != null) GameManager.Instance.Continue();   // the end screen is up
        }
        else if (paused) Resume();
        else Pause();
    }

    // Called when the app goes to the background. The round waits in the pause box instead of running on unseen.
    // shortcut: the round's loot lives only in memory; if Android kills the app in the background it is lost. Saving a round to resume needs a save format.
    void OnApplicationPause(bool pausing)
    {
        if (pausing && gearVisible && !paused) Pause();
    }

    void OnDestroy()
    {
        if (paused) Time.timeScale = savedTimeScale;   // never leave the next scene frozen
    }

    void Pause()
    {
        savedTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        paused = true;
        confirmRetreat = false;
        layer.SetActive(true);
        BuildBox();
    }

    void Resume()
    {
        Time.timeScale = savedTimeScale;
        paused = false;
        layer.SetActive(false);
    }

    // Rebuilt from scratch after every change, like the menu's settings popup.
    void BuildBox()
    {
        for (int i = box.childCount - 1; i >= 0; i--) Destroy(box.GetChild(i).gameObject);

        RectTransform list = UIKit.NewVList(box, 14f);
        UIKit.Anchor(list, 0.05f, 0.03f, 0.95f, 0.97f);
        TextMeshProUGUI title = UIKit.NewText(list, confirmRetreat ? "RETREAT?" : "PAUSED", 60, TextAnchor.MiddleCenter, UIKit.TextRole.Title);
        UIKit.Size(title.transform, -1f, 90f);

        if (confirmRetreat)
        {
            // The confirm step replaces the settings, so the box never grows past the screen.
            string text = GameManager.AbandonKeepsAll
                ? "Between waves: you keep all your loot.\nThe level starts again from wave 1."
                : "During a wave this counts as a loss:\nyou keep half the materials and no blueprints.";
            TextMeshProUGUI info = UIKit.NewText(list, text, 36, TextAnchor.MiddleCenter);
            info.color = UIKit.TextSoft;
            UIKit.Size(info.transform, -1f, 220f);
            RectTransform confirmRow = UIKit.NewHRow(list, 100f);
            Button cancel = UIKit.NewButton(confirmRow, "CANCEL", UIKit.Grey, -1f, 100f, 40);
            cancel.onClick.AddListener(() => { confirmRetreat = false; BuildBox(); });
            Button leave = UIKit.NewButton(confirmRow, "CONFIRM", UIKit.Red, -1f, 100f, 40);
            leave.onClick.AddListener(() => { if (GameManager.Instance != null) GameManager.Instance.Abandon(); });
            return;
        }

        UIKit.AddSettingsRows(list, BuildBox);
        // One row for both, so the box is no taller than before.
        RectTransform row = UIKit.NewHRow(list, 100f);
        Button retreat = UIKit.NewButton(row, "RETREAT", UIKit.Red, -1f, 100f, 40);
        retreat.onClick.AddListener(() => { confirmRetreat = true; BuildBox(); });
        Button resume = UIKit.NewButton(row, "RESUME", UIKit.Green, -1f, 100f, 44);
        resume.onClick.AddListener(Resume);
    }
}

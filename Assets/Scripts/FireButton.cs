using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// A hold-to-fire button. While it is held, the turret fires even if no enemy is in the cone
// (for shooting walls). Put this on a UI Image. In the editor the Space key does the same.
// Turrets with a fuel capsule also get a RELOAD button above it (R in the editor).
[RequireComponent(typeof(Image))]
public class FireButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    [Header("Look")]
    public Color idleColor = new Color32(0x7F, 0xD4, 0xE6, 150);   // holo cyan
    public Color heldColor = new Color32(0x7F, 0xD4, 0xE6, 255);
    public Color chargeColor = Color.white;                          // heat / fuel / battery bar: must stand out on the held button
    public Color lockedColor = new Color32(0xFF, 0x5A, 0x1F, 255);   // the bar while the weapon is locked

    bool held;
    int activePointer = int.MinValue;
    Image image;
    Image bar;               // made on first use: most turrets have no limit
    bool locked;
    int shownSteps = -1;     // charge on the bar in 1/50 steps, -1 = no bar
    const int BarSteps = 50;
    Button reloadButton;     // made on first use: only turrets with a manual reload
    bool reloadAsked;

    public bool IsHeld
    {
        get
        {
            if (held) return true;
            var kb = Keyboard.current;
            return kb != null && kb.spaceKey.isPressed;   // editor testing
        }
    }

    void Awake()
    {
        image = GetComponent<Image>();
        image.color = idleColor;
    }

    // charge: 1 = full. Called every frame, so it only touches the UI when something visible changes,
    // otherwise the canvas would be rebuilt every time.
    public void ShowCharge(float charge, bool isLocked, bool visible)
    {
        int steps = visible ? Mathf.RoundToInt(Mathf.Clamp01(charge) * BarSteps) : -1;
        if (steps == shownSteps && isLocked == locked) return;
        shownSteps = steps;
        locked = isLocked;
        ApplyColor();

        if (bar == null)
        {
            if (!visible) return;
            var go = new GameObject("ChargeBar", typeof(RectTransform), typeof(Image));
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            bar = go.GetComponent<Image>();
            bar.raycastTarget = false;
            bar.rectTransform.anchorMin = bar.rectTransform.offsetMin = bar.rectTransform.offsetMax = Vector2.zero;
        }

        bar.enabled = visible;
        bar.color = locked ? lockedColor : chargeColor;
        // Stretched by its anchors: with no sprite, Image.fillAmount would do nothing.
        bar.rectTransform.anchorMax = new Vector2(Mathf.Max(0, steps) / (float)BarSteps, 0.12f);
    }

    // Shows RELOAD for turrets that need it; ready = there is something to reload. Called every frame.
    public void ShowReload(bool visible, bool ready)
    {
        if (reloadButton == null)
        {
            if (!visible) return;
            // A child with its own Button, so pressing it does not also press the fire button.
            reloadButton = UIKit.NewButton(transform, "RELOAD", UIKit.Amber, -1f, -1f);
            reloadButton.gameObject.layer = gameObject.layer;
            UIKit.Anchor((RectTransform)reloadButton.transform, 0f, 1.12f, 1f, 1.55f);
            // Never selected, or Space (fire in the editor) would also "submit" it.
            reloadButton.navigation = new Navigation { mode = Navigation.Mode.None };
            reloadButton.onClick.AddListener(() => reloadAsked = true);
        }

        if (reloadButton.gameObject.activeSelf != visible) reloadButton.gameObject.SetActive(visible);
        if (reloadButton.interactable != ready) reloadButton.interactable = ready;
    }

    // True once after RELOAD was pressed. The weapon asks each frame, so there is nothing to unsubscribe.
    public bool ConsumeReload()
    {
        var kb = Keyboard.current;
        bool asked = reloadAsked || (kb != null && kb.rKey.wasPressedThisFrame);
        reloadAsked = false;
        return asked;
    }

    // Held or idle colour, dimmed while the weapon is locked.
    void ApplyColor()
    {
        Color c = held ? heldColor : idleColor;
        if (locked) c.a *= 0.4f;
        image.color = c;
    }

    public void OnPointerDown(PointerEventData e)
    {
        if (held) return;
        held = true;
        activePointer = e.pointerId;
        ApplyColor();
    }

    // Also called when the finger slides off the button, so it never gets stuck on.
    public void OnPointerUp(PointerEventData e)
    {
        if (!held || e.pointerId != activePointer) return;
        Release();
    }

    void OnDisable()
    {
        reloadAsked = false;
        Release();
    }

    void Release()
    {
        held = false;
        activePointer = int.MinValue;
        if (image != null) ApplyColor();
    }
}

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Buttons shrink a little while pressed. Set once, no Update.
public class PressScale : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    const float Pressed = 0.96f;

    Selectable selectable;

    void Awake() { selectable = GetComponent<Selectable>(); }

    public void OnPointerDown(PointerEventData e)
    {
        if (selectable == null || selectable.interactable) transform.localScale = new Vector3(Pressed, Pressed, 1f);
    }

    public void OnPointerUp(PointerEventData e) { transform.localScale = Vector3.one; }
    public void OnPointerExit(PointerEventData e) { transform.localScale = Vector3.one; }
    void OnDisable() { transform.localScale = Vector3.one; }
}

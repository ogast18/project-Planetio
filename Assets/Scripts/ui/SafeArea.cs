using UnityEngine;

// Fits this rect to the part of the screen not covered by notches or rounded corners (landscape: left and right edges).
// Put it on a UI child that holds the real content; UIKit.NewSafeArea adds it for code-built UI.
// shortcut: measured once in Awake, so it does not follow a rotation or a window resize; re-run Apply on a resize if that matters.
[RequireComponent(typeof(RectTransform))]
public class SafeArea : MonoBehaviour
{
    void Awake() { Apply(); }

    void Apply()
    {
        var rt = (RectTransform)transform;
        Rect safe = Screen.safeArea;
        rt.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
        rt.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}

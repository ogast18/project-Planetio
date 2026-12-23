using UnityEngine;

// A line from an attribute slot on the 3D base (hangar slots view) to that slot's square in the UI, with a dot on the slot.
// Runs after HangarPreview has moved the camera, so the line does not lag behind the model.
[DefaultExecutionOrder(100)]
public class SlotLine : MonoBehaviour
{
    const float Thickness = 4f, DotSize = 18f;   // reference pixels

    HangarPreview preview;
    int slot;
    RectTransform area, target, line, dot;
    readonly Vector3[] corners = new Vector3[4];
    Vector2 lastFrom, lastTo;
    bool shown;

    public static void Add(RectTransform parent, HangarPreview preview, int slot, RectTransform target)
    {
        var go = new GameObject("SlotLine", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var self = go.AddComponent<SlotLine>();
        self.area = (RectTransform)go.transform;
        UIKit.Anchor(self.area, 0f, 0f, 1f, 1f);
        self.preview = preview;
        self.slot = slot;
        self.target = target;

        self.line = self.NewShape("Line", new Vector2(0f, 0.5f));
        self.dot = self.NewShape("Dot", new Vector2(0.5f, 0.5f));
        self.dot.sizeDelta = new Vector2(DotSize, DotSize);
        self.dot.localRotation = Quaternion.Euler(0f, 0f, 45f);
        self.Show(false);
    }

    // A plain coloured quad, placed from the centre of the area.
    RectTransform NewShape(string name, Vector2 pivot)
    {
        RectTransform rt = UIKit.NewPanel(area, name, UIKit.Blue);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = pivot;
        return rt;
    }

    void Show(bool show)
    {
        shown = show;
        line.gameObject.SetActive(show);
        dot.gameObject.SetActive(show);
    }

    void LateUpdate()
    {
        if (!preview.SlotPoint(slot, out Vector2 screen))
        {
            if (shown) Show(false);
            return;
        }

        // Ends at the middle of the square's left or right side, whichever faces the slot. Overlay canvas: world = screen pixels.
        target.GetWorldCorners(corners);
        bool left = screen.x < (corners[0].x + corners[2].x) * 0.5f;
        Vector2 end = left ? (corners[0] + corners[1]) * 0.5f : (corners[2] + corners[3]) * 0.5f;

        // Into the area's own space, which is in reference pixels whatever the canvas scale.
        RectTransformUtility.ScreenPointToLocalPointInRectangle(area, screen, null, out Vector2 from);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(area, end, null, out Vector2 to);
        from -= area.rect.center;
        to -= area.rect.center;
        if (shown && from == lastFrom && to == lastTo) return;   // nothing moved: leave the canvas alone
        lastFrom = from;
        lastTo = to;
        if (!shown) Show(true);

        Vector2 d = to - from;
        line.anchoredPosition = from;
        line.sizeDelta = new Vector2(d.magnitude, Thickness);
        line.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        dot.anchoredPosition = from;
    }
}

using System.Collections;
using UnityEngine;

// Opening animation for a popup, pause box or end screen: a short hologram flicker, then a fade in with a small scale up.
// It plays every time the object turns on, and runs only while it plays (a coroutine, no Update).
// Uses unscaled time, so it also works while the game is paused (timeScale 0).
[RequireComponent(typeof(CanvasGroup))]
public class UIAnim : MonoBehaviour
{
    const float Duration = 0.18f, FlickerTime = 0.08f, StartScale = 0.97f;

    CanvasGroup group;

    void OnEnable()
    {
        if (group == null) group = GetComponent<CanvasGroup>();
        StartCoroutine(Play());
    }

    void OnDisable() { Finish(); }

    IEnumerator Play()
    {
        for (float t = 0f; t < Duration; t += Time.unscaledDeltaTime)
        {
            float k = t / Duration;
            // The flicker jumps between two alphas every 1/60 s, then the fade takes over.
            group.alpha = t < FlickerTime ? ((int)(t * 60f) & 1) == 0 ? 0.2f : 0.7f : k;
            float s = Mathf.Lerp(StartScale, 1f, k);
            transform.localScale = new Vector3(s, s, 1f);
            yield return null;
        }
        Finish();
    }

    void Finish()
    {
        if (group != null) group.alpha = 1f;
        transform.localScale = Vector3.one;
    }
}

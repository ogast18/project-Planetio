using UnityEngine;

// Sets the frame rate and shows a small FPS counter. It starts by itself, so you don't need
// to add it to any scene. Phones default to 30 FPS, which makes sticks feel laggy on their own.
public class PerformanceSettings : MonoBehaviour
{
    // The FPS counter, switched in the menu settings. Off until chosen.
    public static bool ShowFps
    {
        get => PlayerPrefs.GetInt("ShowFps", 0) == 1;
        set => PlayerPrefs.SetInt("ShowFps", value ? 1 : 0);
    }

    // The player's choice (60 or 120 in the menu settings), kept between runs. 120 until chosen.
    public static int TargetFps
    {
        get => PlayerPrefs.GetInt("TargetFps", 120);
        set { PlayerPrefs.SetInt("TargetFps", value); Application.targetFrameRate = value; }
    }

    float smoothDelta = 1f / 60f;
    float labelTimer;
    string label = "";
    GUIStyle style;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = TargetFps;

        var go = new GameObject("PerformanceSettings");
        DontDestroyOnLoad(go);
        go.AddComponent<PerformanceSettings>();
    }

    void Update()
    {
        if (!ShowFps) return;
        smoothDelta += (Time.unscaledDeltaTime - smoothDelta) * 0.1f;

        // Refresh the text a few times per second so it doesn't create garbage every frame.
        labelTimer -= Time.unscaledDeltaTime;
        if (labelTimer <= 0f)
        {
            labelTimer = 0.25f;
            label = (1f / Mathf.Max(0.0001f, smoothDelta)).ToString("0") + " FPS   "
                  + (smoothDelta * 1000f).ToString("0.0") + " ms";
        }
    }

    void OnGUI()
    {
        if (!ShowFps) return;

        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(18, Screen.height / 30),
                fontStyle = FontStyle.Bold
            };
            style.normal.textColor = Color.white;
        }

        GUI.Label(new Rect(Screen.width * 0.02f, Screen.height * 0.02f, Screen.width * 0.5f, Screen.height * 0.1f),
                  label, style);
    }
}

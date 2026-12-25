using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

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

    // The player's choice (60 or 120 in the menu settings), kept between runs. 60 until chosen.
    public static int TargetFps
    {
        get => PlayerPrefs.GetInt("TargetFps", 60);
        set { PlayerPrefs.SetInt("TargetFps", value); Application.targetFrameRate = value; }
    }

    // The player's graphics choice, kept between runs: 0 = LOW, 1 = MEDIUM, 2 = HIGH. MEDIUM until chosen.
    public static int Graphics
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt("Graphics", 1), 0, 2);
        set { PlayerPrefs.SetInt("Graphics", value); ApplyGraphics(); }
    }

    // Graphics without the PlayerPrefs lookup, for code that reads it every frame.
    public static int CurrentGraphics { get; private set; } = 1;

    // Per level (LOW, MEDIUM, HIGH). All quality levels share one URP asset, so the asset itself is changed.
    static readonly float[] RenderScales = { 0.7f, 0.85f, 1f };
    static readonly int[] MsaaSamples = { 1, 1, 2 };
    static readonly float[] ShadowDistances = { 0f, 42f, 42f };   // 0 = no shadows; the follow camera sees ground up to ~40 m away
    static readonly int[] ShadowMapSizes = { 1024, 1024, 2048 };
    const float OverviewShadowDistance = 85f;                      // the whole-map view looks from much farther
    static readonly int[] AdditionalLights = { 1, 4, 8 };         // glow lights one object can take; LOW has none on (URP's minimum is kept at 1)

    // Raised after a graphics level is applied, so glow lights follow it without checking every frame.
    public static event System.Action GraphicsChanged;

    // The camera is showing the whole map (base placement), so shadows must reach farther.
    public static bool Overview
    {
        set { overview = value; ApplyShadowDistance(); }
    }
    static bool overview;

    static UniversalRenderPipelineAsset urp;       // our own copy of the asset; the project asset is never touched
#if UNITY_EDITOR
    static RenderPipelineAsset original;           // put back when play mode ends, so the project settings stay clean
    static bool inQuality;
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        urp = null;
        overview = false;
        GraphicsChanged = null;
#if UNITY_EDITOR
        original = null;
#endif
    }

    // Clones the active URP asset once, makes the clone the active one, then applies the chosen level to it.
    static void ApplyGraphics()
    {
        CurrentGraphics = Graphics;
        if (urp == null)
        {
            var source = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (source == null) return;     // not running URP: nothing to change
            urp = Instantiate(source);

            // The quality level's own asset wins over the default one, so replace whichever is in use.
            bool inQ = QualitySettings.renderPipeline != null;
            if (inQ) QualitySettings.renderPipeline = urp;
            else GraphicsSettings.defaultRenderPipeline = urp;
#if UNITY_EDITOR
            original = source;
            inQuality = inQ;
            Application.quitting += RestoreAsset;
#endif
        }

        int g = Graphics;
        urp.renderScale = RenderScales[g];
        urp.msaaSampleCount = MsaaSamples[g];
        urp.mainLightShadowmapResolution = ShadowMapSizes[g];
        urp.supportsHDR = g > 0;        // bloom and tonemapping need it (MEDIUM and HIGH)
        urp.maxAdditionalLightsCount = AdditionalLights[g];
        ApplyShadowDistance();
        GraphicsChanged?.Invoke();
    }

    static void ApplyShadowDistance()
    {
        if (urp == null) return;
        float near = ShadowDistances[CurrentGraphics];
        urp.shadowDistance = overview && near > 0f ? OverviewShadowDistance : near;
    }

#if UNITY_EDITOR
    static void RestoreAsset()
    {
        Application.quitting -= RestoreAsset;
        if (inQuality) QualitySettings.renderPipeline = original;
        else GraphicsSettings.defaultRenderPipeline = original;
        if (urp != null) Destroy(urp);
    }
#endif

    float smoothDelta = 1f / 60f;
    float labelTimer;
    string label = "";
    GUIStyle style;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = TargetFps;
        ApplyGraphics();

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

using UnityEngine;

// A small coloured light on something that glows, so it lights its surroundings. It never casts shadows.
// The graphics setting scales it: off on LOW (no cost at all), weak on MEDIUM, full on HIGH.
public class GlowLight : MonoBehaviour
{
    static readonly float[] Share = { 0f, 0.2f, 1f };   // LOW, MEDIUM, HIGH
    const float MinIntensity = 0.001f;                   // below this the light is switched off, so it costs nothing

    Light lamp;
    float intensity;
    float level = 1f;

    // 0..1 on top of the intensity, for lights that heat up, flicker or flash. Cheap to set every frame.
    public float Level
    {
        get => level;
        set
        {
            value = Mathf.Clamp01(value);
            if (value == level) return;
            level = value;
            Apply();
        }
    }

    // A point light, or a spot light when an angle is given (turn the returned object to aim it).
    // range is in world metres: the parent's scale does not change it.
    public static GlowLight Add(Transform parent, Vector3 worldPosition, Color color, float intensity, float range, float spotAngle = 0f)
    {
        var go = new GameObject("GlowLight");
        go.transform.SetParent(parent, false);
        go.transform.position = worldPosition;

        var glow = go.AddComponent<GlowLight>();
        var lamp = go.AddComponent<Light>();
        lamp.type = spotAngle > 0f ? LightType.Spot : LightType.Point;
        if (spotAngle > 0f)
        {
            lamp.spotAngle = spotAngle;
            lamp.innerSpotAngle = spotAngle * 0.2f;   // soft edge on the ground
        }
        lamp.color = color;
        lamp.range = range;
        lamp.shadows = LightShadows.None;

        glow.lamp = lamp;
        glow.intensity = intensity;
        glow.Apply();
        return glow;
    }

    void OnEnable()
    {
        PerformanceSettings.GraphicsChanged += Apply;
        Apply();
    }

    void OnDisable() { PerformanceSettings.GraphicsChanged -= Apply; }

    void Apply()
    {
        if (lamp == null) return;   // OnEnable runs before Add has made the light
        float value = intensity * level * Share[PerformanceSettings.CurrentGraphics];
        bool on = value > MinIntensity;
        lamp.enabled = on;
        if (on) lamp.intensity = value;
    }
}

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Gives a level its planet's light (PlanetDef.lighting): sun, sky fill, background and post-processing.
// MapBuilder adds it, so no scene needs wiring. It follows the graphics setting live.
public class PlanetLighting : MonoBehaviour
{
    // Index in the URP asset's renderer list of the copy that has ambient occlusion (HIGH only).
    const int OcclusionRenderer = 2;

    PlanetLight look;
    UniversalAdditionalLightData sunData;
    UniversalAdditionalCameraData cameraData;
    VolumeProfile profile;   // our own copy of the planet's asset, because the bloom cost changes per level
    Bloom bloom;
    int applied = -1;

    public void Init(PlanetLight planetLight) => look = planetLight;

    void Start()
    {
        Light sun = RenderSettings.sun;
        if (sun != null)
        {
            sun.color = look.sunColor;
            sun.intensity = look.sunIntensity;
            sun.transform.rotation = Quaternion.Euler(look.sunElevation, look.sunHeading, 0f);
            sun.shadows = LightShadows.Soft;
            sunData = sun.GetUniversalAdditionalLightData();
        }

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = look.ambientSky;
        RenderSettings.ambientEquatorColor = look.ambientHorizon;
        RenderSettings.ambientGroundColor = look.ambientGround;

        Camera cam = Camera.main;
        if (cam != null)
        {
            cam.backgroundColor = look.background;
            cameraData = cam.GetUniversalAdditionalCameraData();
        }

        if (look.profile != null)
        {
            var volume = gameObject.AddComponent<Volume>();
            volume.sharedProfile = look.profile;
            profile = volume.profile;   // instantiates the copy
            profile.TryGet(out bloom);
        }
        Apply();
    }

    void Update()
    {
        if (applied != PerformanceSettings.CurrentGraphics) Apply();
    }

    // LOW: only the colours above. MEDIUM: post with cheap bloom, cheap soft shadows. HIGH: everything.
    void Apply()
    {
        applied = PerformanceSettings.CurrentGraphics;
        bool high = applied == 2;

        if (sunData != null) sunData.softShadowQuality = high ? SoftShadowQuality.Medium : SoftShadowQuality.Low;
        if (cameraData != null)
        {
            cameraData.renderPostProcessing = applied > 0 && profile != null;
            cameraData.SetRenderer(high ? OcclusionRenderer : -1);   // -1 = the default renderer
        }
        if (bloom != null)
        {
            bloom.downscale.Override(high ? BloomDownscaleMode.Half : BloomDownscaleMode.Quarter);
            bloom.maxIterations.Override(high ? 6 : 4);
        }
    }

    void OnDestroy()
    {
        if (profile == null) return;
        foreach (VolumeComponent c in profile.components) Destroy(c);
        Destroy(profile);
    }
}

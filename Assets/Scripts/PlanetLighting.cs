using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Gives a level its planet's light (PlanetDef.lighting): sun, sky fill, background and post-processing.
// MapBuilder adds it, so no scene needs wiring. It follows the graphics setting live.
// The hangar adds it with its own camera: then it also sets the sky and haze, and everything it changed is put back
// whenever it is switched off, because the menu's other pages share the same scene.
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

    Camera view;             // set = the hangar's: apply on enable, restore on disable. Null = the level's main camera
    Material sky;
    float haze;

    // What the scene had before, for the restore.
    AmbientMode ambientMode;
    Color ambientSkyWas, ambientHorizonWas, ambientGroundWas, fogColorWas, sunColorWas;
    float fogDensityWas, sunIntensityWas;
    bool fogWas, saved;
    FogMode fogModeWas;
    Material skyWas;
    Quaternion sunRotationWas;
    LightShadows sunShadowsWas;
    SoftShadowQuality softShadowsWas;

    public void Init(PlanetLight planetLight) => look = planetLight;

    // Call while the object is inactive, so OnEnable finds everything set.
    public void Init(PlanetLight planetLight, Camera target, Material skyMaterial, float hazeDensity)
    {
        look = planetLight;
        view = target;
        sky = skyMaterial;
        haze = hazeDensity;
    }

    void Start()
    {
        if (view == null) Light();
    }

    void OnEnable()
    {
        if (view == null) return;
        Save();
        Light();
    }

    void OnDisable()
    {
        if (saved) Restore();
    }

    void Light()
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

        if (view != null)
        {
            RenderSettings.fog = haze > 0f && sky != null;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = haze;
            if (sky != null)
            {
                RenderSettings.fogColor = sky.GetColor("_Horizon");   // the land fades into the sky's horizon
                RenderSettings.skybox = sky;
            }
        }

        Camera cam = view != null ? view : Camera.main;
        if (cam != null)
        {
            cam.backgroundColor = look.background;
            cameraData = cam.GetUniversalAdditionalCameraData();
        }

        if (look.profile != null && profile == null)
        {
            var volume = gameObject.AddComponent<Volume>();
            volume.sharedProfile = look.profile;
            profile = volume.profile;   // instantiates the copy
            profile.TryGet(out bloom);
        }
        Apply();
    }

    void Save()
    {
        saved = true;
        ambientMode = RenderSettings.ambientMode;
        ambientSkyWas = RenderSettings.ambientSkyColor;
        ambientHorizonWas = RenderSettings.ambientEquatorColor;
        ambientGroundWas = RenderSettings.ambientGroundColor;
        fogWas = RenderSettings.fog;
        fogModeWas = RenderSettings.fogMode;
        fogColorWas = RenderSettings.fogColor;
        fogDensityWas = RenderSettings.fogDensity;
        skyWas = RenderSettings.skybox;
        Light sun = RenderSettings.sun;
        if (sun == null) return;
        sunColorWas = sun.color;
        sunIntensityWas = sun.intensity;
        sunRotationWas = sun.transform.rotation;
        sunShadowsWas = sun.shadows;
        softShadowsWas = sun.GetUniversalAdditionalLightData().softShadowQuality;
    }

    void Restore()
    {
        saved = false;
        RenderSettings.ambientSkyColor = ambientSkyWas;
        RenderSettings.ambientEquatorColor = ambientHorizonWas;
        RenderSettings.ambientGroundColor = ambientGroundWas;
        RenderSettings.ambientMode = ambientMode;
        RenderSettings.fog = fogWas;
        RenderSettings.fogMode = fogModeWas;
        RenderSettings.fogColor = fogColorWas;
        RenderSettings.fogDensity = fogDensityWas;
        RenderSettings.skybox = skyWas;
        Light sun = RenderSettings.sun;
        if (sun == null) return;
        sun.color = sunColorWas;
        sun.intensity = sunIntensityWas;
        sun.transform.rotation = sunRotationWas;
        sun.shadows = sunShadowsWas;
        sun.GetUniversalAdditionalLightData().softShadowQuality = softShadowsWas;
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

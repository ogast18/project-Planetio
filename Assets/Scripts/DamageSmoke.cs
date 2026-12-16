using UnityEngine;

// Smoke rising from a badly damaged vehicle or base. Polls the health ratio (healing fires no event),
// and only touches the particle system when the damage stage changes.
public class DamageSmoke : MonoBehaviour
{
    [Tooltip("Below this share of max HP: light smoke")]
    [SerializeField] float lightBelow = 0.5f;
    [Tooltip("Below this share of max HP: dark, dense smoke")]
    [SerializeField] float heavyBelow = 0.25f;
    [Tooltip("Particles per second in the light stage")]
    [SerializeField] float lightRate = 5f;
    [Tooltip("Particles per second in the heavy stage")]
    [SerializeField] float heavyRate = 12f;

    Health health;
    float height;
    ParticleSystem ps;
    Transform smoke;
    int stage = -1;   // -1 = not set yet, so the first LateUpdate applies stage 0

    public static DamageSmoke Attach(Health health, float height)
    {
        if (health == null) return null;
        Material mat = Resources.Load<Material>("GroundFx");
        if (mat == null) return null;

        var smoke = health.gameObject.AddComponent<DamageSmoke>();
        smoke.health = health;
        smoke.height = height;

        // Child of the object so it is destroyed with it; its position is set in world space each frame (the object may be scaled).
        var go = new GameObject("Smoke");
        go.transform.SetParent(health.transform, false);
        smoke.smoke = go.transform;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);   // can't change duration while playing
        smoke.ps = ps;

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 30;
        main.startLifetime = 1.6f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
        main.gravityModifier = -0.05f;

        var emission = ps.emission;
        emission.rateOverTime = 0f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.radius = 0.2f;
        shape.angle = 12f;
        shape.rotation = new Vector3(-90f, 0f, 0f);   // the cone points along +Z by default, so tilt it up

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 2.2f));

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = new ParticleSystem.MinMaxGradient(gradient);

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.sharedMaterial = mat;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;

        ps.Play();
        return smoke;
    }

    void LateUpdate()
    {
        smoke.SetPositionAndRotation(health.transform.position + Vector3.up * height, Quaternion.identity);

        float ratio = health.maxHealth > 0f ? health.Current / health.maxHealth : 1f;
        int next = !health.IsAlive || ratio >= lightBelow ? 0 : ratio >= heavyBelow ? 1 : 2;
        if (next == stage) return;
        stage = next;

        // Rate 0 only stops new smoke; the particles already in the air fade out on their own.
        var main = ps.main;
        var emission = ps.emission;
        emission.rateOverTime = next == 0 ? 0f : next == 1 ? lightRate : heavyRate;
        if (next == 1) { main.startColor = new Color(0.55f, 0.55f, 0.55f, 0.55f); main.startSizeMultiplier = 1f; }
        else if (next == 2) { main.startColor = new Color(0.25f, 0.25f, 0.25f, 0.75f); main.startSizeMultiplier = 1.3f; }
    }
}

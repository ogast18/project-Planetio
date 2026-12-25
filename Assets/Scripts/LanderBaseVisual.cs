using UnityEngine;

// Moves the lander base's door and four legs, and makes its thruster flames and landing dust. The pieces are
// found by name, so an old base model without them simply does nothing. No Update: BasePlacement drives it.
// The effects use the shared materials of Vfx; without them nothing is shown.
public class LanderBaseVisual : MonoBehaviour
{
    [Tooltip("How far the legs fold up in flight, in degrees around the local X axis")]
    [SerializeField] float legFoldAngle = 100f;
    [Tooltip("How far the door swings down to become a ramp, in degrees around the local X axis")]
    [SerializeField] float doorOpenAngle = -103f;

    [Tooltip("Thruster nozzles under the hull, in base-local metres")]
    [SerializeField] Vector3[] nozzles = { new Vector3(1f, 0.25f, 1.3f), new Vector3(-1f, 0.25f, 1.3f), new Vector3(1f, 0.25f, -0.7f), new Vector3(-1f, 0.25f, -0.7f) };
    [Tooltip("Radius of the dust ring, in metres (just inside the hull edge)")]
    [SerializeField] float dustRadius = 2.2f;
    [Tooltip("Dust per second at full strength")]
    [SerializeField] float dustMaxRate = 60f;
    [Tooltip("How many dust puffs the touchdown blast throws out")]
    [SerializeField] int dustBurstCount = 70;

    const float DustY = 0.15f;             // above the ground, so the billboards are not cut in half by it
    static readonly Color DefaultGround = new Color(0.62f, 0.52f, 0.38f);
    static readonly string[] LegNames = { "Base_Leg_FL", "Base_Leg_FR", "Base_Leg_BL", "Base_Leg_BR" };

    Transform door;
    Quaternion doorRest;
    readonly Transform[] legs = new Transform[4];
    readonly Quaternion[] legRest = new Quaternion[4];
    bool found;
    ParticleSystem[] flames;
    ParticleSystem dust;

    // Lazy, not Awake: this component is added to a base that is still inactive, and the rest pose must be read before the first move.
    void Find()
    {
        if (found) return;
        found = true;

        // Only the current tier's model: a replaced one stays in the hierarchy until the end of the frame.
        PlayerBase owner = GetComponent<PlayerBase>();
        Transform root = owner != null && owner.Model != null ? owner.Model : transform;

        door = FindDeep(root, "Base_Door");
        if (door != null) doorRest = door.localRotation;
        for (int i = 0; i < legs.Length; i++)
        {
            legs[i] = FindDeep(root, LegNames[i]);
            if (legs[i] != null) legRest[i] = legs[i].localRotation;
        }
    }

    // The model was replaced: look the parts up again on the next call.
    public void Forget() { found = false; }

    // 0 = folded (flight), 1 = deployed (feet on the ground).
    public void SetLegs(float deployed01)
    {
        Find();
        Quaternion fold = Quaternion.AngleAxis(legFoldAngle, Vector3.right);
        for (int i = 0; i < legs.Length; i++)
            if (legs[i] != null) legs[i].localRotation = Quaternion.Slerp(legRest[i] * fold, legRest[i], deployed01);
    }

    // 0 = closed, 1 = open as a ramp.
    public void SetDoor(float open01)
    {
        Find();
        if (door != null)
            door.localRotation = Quaternion.Slerp(doorRest, doorRest * Quaternion.AngleAxis(doorOpenAngle, Vector3.right), open01);
    }

    // Flames out of the four nozzles, straight down. Off lets the flames die out instead of vanishing.
    public void SetThrusters(bool on)
    {
        if (flames == null)
        {
            if (!on) return;
            BuildFlames();
            if (flames == null) return;
        }
        foreach (ParticleSystem ps in flames)
        {
            if (on) ps.Play();
            else ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    // Continuous dust pushed outwards along the ground while the base is near it. strength01 = 0 stops it.
    public void Dust(float strength01)
    {
        if (!PlaceDust()) return;
        var em = dust.emission;
        em.rateOverTime = Mathf.Clamp01(strength01) * dustMaxRate;
    }

    // One big puff at touchdown.
    public void DustBurst()
    {
        if (!PlaceDust()) return;
        var em = dust.emission;
        em.rateOverTime = 0f;
        dust.Emit(dustBurstCount);
    }

    void BuildFlames()
    {
        Material mat = Vfx.FireMaterial;
        if (mat == null) return;

        flames = new ParticleSystem[nozzles.Length];
        for (int i = 0; i < nozzles.Length; i++)
        {
            ParticleSystem ps = NewParticles("Flame_" + i, mat);
            Transform t = ps.transform;
            t.localPosition = nozzles[i];
            t.rotation = Quaternion.LookRotation(Vector3.down);   // the cone points along local +Z, so straight down in the world
            flames[i] = ps;

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.maxParticles = 25;
            main.startLifetime = 0.35f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
            main.startColor = Color.white;

            var emission = ps.emission;
            emission.rateOverTime = 70f;                          // ~maxParticles / lifetime

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 8f;
            shape.radius = 0.15f;
            Vfx.UseTile(ps, Vfx.GlowTile);

            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.95f, 0.7f), 0f), new GradientColorKey(new Color(1f, 0.5f, 0.1f), 0.5f), new GradientColorKey(new Color(1f, 0.3f, 0f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(gradient);
        }
    }

    // Builds the dust system on first use and moves it under the base centre. False when the material is missing.
    bool PlaceDust()
    {
        if (dust == null)
        {
            Material mat = Vfx.SmokeMaterial;
            if (mat == null) return false;

            dust = NewParticles("LandingDust", mat);
            Vfx.UseTile(dust, Vfx.CloudTile);
            dust.transform.rotation = Quaternion.identity;

            PlanetDef planet = MapBuilder.CurrentPlanet();
            Color c = Color.Lerp(planet != null ? planet.groundColor : DefaultGround, Color.white, 0.5f);   // paler than the ground, so it reads against it

            var main = dust.main;
            main.loop = true;
            main.playOnAwake = true;
            main.maxParticles = 120;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
            main.startColor = new Color(c.r, c.g, c.b, 0.85f);

            var emission = dust.emission;
            emission.rateOverTime = 0f;

            // A flat circle emits outwards along its radius, so from the rim the dust leaves the base along the ground.
            var shape = dust.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = dustRadius;
            shape.radiusThickness = 0f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var slow = dust.limitVelocityOverLifetime;
            slow.enabled = true;
            slow.limit = 1.5f;
            slow.dampen = 0.15f;

            var size = dust.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 3f));

            var fade = dust.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(gradient);

            dust.Play();
        }
        Vector3 p = transform.position;
        dust.transform.position = new Vector3(p.x, DustY, p.z);
        return true;
    }

    // A world-space particle system child with the shared material. Stopped, so its settings can be changed.
    ParticleSystem NewParticles(string name, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);   // can't change duration while playing
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.gravityModifier = 0f;

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.sharedMaterial = mat;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
        return ps;
    }

    internal static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }
}

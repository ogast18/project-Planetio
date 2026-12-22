using UnityEngine;

/// <summary>
/// Flamethrower model: plays a flame particle effect for as long as the weapon is firing, and swaps the fuel capsules
/// on top of the turret while the weapon reloads. The flame is set up here (the prefab only gives
/// the particle system): it leaves the muzzle and spreads to the width of the aim cone by the end of the turret's range.
/// While the weapon fires, the flame is kept running: if the particle system stops by itself (a swap in the middle
/// of firing), it is started again.
/// </summary>
public class FlameTurretVisual : TurretVisual
{
    [Header("Flame")]
    [Tooltip("A ParticleSystem on a child object at the nozzle. Its look is set by this script")]
    [SerializeField] ParticleSystem flame;

    const float FlameSpeed = 14f;       // metres per second
    const float FlameSize = 3f;       // metres, at the end of the range
    const float FlameRate = 130f;        // puffs per second
    const float NozzleRadius = 0.03f;

    const string CapsulePrefix = "Flame_Capsule";
    const float Stagger = 0.06f;        // share of the reload each capsule starts after the one before

    class Capsule
    {
        public Transform t;
        public Renderer[] renderers;
        public Vector3 restPos;
        public Quaternion restRot;
        public Vector3 back, up, right;   // one metre each, in the parent's space
        public float shown;               // progress of the last frame, to puff once at the click
        public bool visible = true;
    }

    Capsule[] capsules;
    bool swapping;

    public override void Initialize(Transform turretRoot)
    {
        base.Initialize(turretRoot);
        FindCapsules();
        SetUpFlame();
    }

    void SetUpFlame()
    {
        if (!flame) return;
        flame.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        flame.transform.localScale = Vector3.one;

        // Looping on, so it can never run out by itself while the turret keeps firing. Off until the weapon starts.
        var main = flame.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.simulationSpeed = 1f;
        main.scalingMode = ParticleSystemScalingMode.Local;   // the model's scale must not stretch the flame
        main.startSpeed = new ParticleSystem.MinMaxCurve(FlameSpeed * 0.8f, FlameSpeed);   // uneven, so puffs do not fly in rows
        main.startSize3D = false;
        main.startSize = FlameSize;
        main.startRotation3D = false;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = 0f;

        var emission = flame.emission;
        emission.rateOverTime = FlameRate;
        emission.burstCount = 0;

        var shape = flame.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.radius = NozzleRadius;
        shape.radiusThickness = 1f;
        shape.position = Vector3.zero;
        shape.rotation = Vector3.zero;
        shape.scale = Vector3.one;

        // Small at the nozzle, so it all visibly comes out of the barrel.
        var size = flame.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.15f), new Keyframe(0.35f, 0.55f), new Keyframe(1f, 1f)));

        // Big soft puffs that glow into each other, so they read as one flame and not as separate sparks.
        var mat = Resources.Load<Material>("VfxParticle");
        if (mat != null) flame.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
        main.startColor = Color.white;
        var fade = flame.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.75f, 0.3f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.05f), 0.4f), new GradientColorKey(new Color(1f, 0.25f, 0.02f), 1f) },
                  new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.5f, 0.5f), new GradientAlphaKey(0f, 1f) });
        fade.color = g;
    }

    public override void OnFireStart()
    {
        base.OnFireStart();
        if (!flame) return;
        Aim();
        flame.Play(true);
    }

    public override void OnFireStop()
    {
        base.OnFireStop();
        if (flame) flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);   // no new flames, the ones out fade away
    }

    // The flame always leaves the muzzle the way the turret aims, whatever way the model was imported, and is kept
    // alive for as long as the weapon is firing.
    protected override void Update()
    {
        base.Update();
        if (Root == null || Weapon == null) return;
        Reload();
        if (!flame || !Weapon.IsFiring) return;

        Aim();
        if (!flame.isEmitting) flame.Play(true);
    }

    // Follows the muzzle, and fits the reach and width to what the weapon damages right now.
    void Aim()
    {
        if (Root == null) return;
        Vector3 from = Muzzle ? Muzzle.position : flame.transform.position;
        flame.transform.SetPositionAndRotation(from, Quaternion.LookRotation(Root.forward, Vector3.up));
        if (Weapon == null) return;

        float range = Mathf.Max(1f, Weapon.Range);
        float lifetime = Mathf.Max(0.5f, Weapon.FlameReach) / FlameSpeed;   // walls stop the flame, like its damage
        var main = flame.main;
        main.startLifetime = lifetime;
        main.maxParticles = Mathf.CeilToInt(FlameRate * range / FlameSpeed) + 8;

        var shape = flame.shape;
        shape.angle = Mathf.Min(Weapon.CurrentConeAngle * 0.5f, 80f);
    }

    // ---- Capsule reload ------------------------------------------------------

    void FindCapsules()
    {
        Transform[] all = GetComponentsInChildren<Transform>(true);
        int count = 0;
        foreach (Transform t in all)
            if (t.name.StartsWith(CapsulePrefix)) count++;

        capsules = new Capsule[count];
        int n = 0;
        foreach (Transform t in all)
        {
            if (!t.name.StartsWith(CapsulePrefix)) continue;

            Transform parent = t.parent;
            float scale = Mathf.Max(0.0001f, parent.lossyScale.y);
            capsules[n++] = new Capsule
            {
                t = t,
                renderers = t.GetComponentsInChildren<Renderer>(true),
                restPos = t.localPosition,
                restRot = t.localRotation,
                // Worked out in the parent's own space, so it is right whatever way the model was imported.
                back = parent.InverseTransformDirection(-Root.forward).normalized / scale,
                up = parent.InverseTransformDirection(Vector3.up).normalized / scale,
                right = parent.InverseTransformDirection(Root.right).normalized / scale,
            };
        }
    }

    // Driven only by the weapon's reload progress, so it pauses and restarts with it.
    void Reload()
    {
        if (!Weapon.Reloading)
        {
            if (!swapping) return;
            swapping = false;
            foreach (Capsule c in capsules)
            {
                c.t.localPosition = c.restPos;
                c.t.localRotation = c.restRot;
                c.shown = 0f;
                Show(c, true);
            }
            return;
        }

        swapping = true;
        float length = 1f - Stagger * Mathf.Max(0, capsules.Length - 1);
        for (int i = 0; i < capsules.Length; i++)
            Pose(capsules[i], Mathf.Clamp01((Weapon.Reload01 - Stagger * i) / length));
    }

    // p: this capsule's own 0..1. Unlock, eject, a new one slides in, click.
    void Pose(Capsule c, float p)
    {
        float back = 0f, up = 0f, pitch = 0f;   // metres behind and above the cradle, degrees of tumble
        bool visible = true;

        if (p < 0.18f)
        {
            float u = p / 0.18f;
            if (u < 0.35f) back = 0.06f * Mathf.Sin(u / 0.35f * Mathf.PI);        // a short jerk as the latch opens
            else back = 0.55f * Mathf.SmoothStep(0f, 1f, (u - 0.35f) / 0.65f);    // slides out of the cradle
        }
        else if (p < 0.45f)
        {
            float u = (p - 0.18f) / 0.27f;
            // shortcut: the ground is flat at the weapon's ground height, upgrade with a raycast if maps get hills
            float drop = Mathf.Max(0.3f, c.t.parent.TransformPoint(c.restPos).y - Weapon.groundHeight - 0.1f);
            back = 0.55f + 1.2f * u;
            up = 2f * u - (2f + drop) * u * u;   // thrown up, then falls to the ground
            pitch = 540f * u;
        }
        else if (p < 0.5f) visible = false;
        else if (p < 0.85f)
        {
            float u = (p - 0.5f) / 0.35f;
            float lineUp = 1f - Mathf.SmoothStep(0f, 1f, u / 0.6f);
            back = 0.7f * (1f - u * u);   // speeds up into the cradle
            up = 0.25f * lineUp;
            pitch = -15f * lineUp;
        }
        else
        {
            float u = (p - 0.85f) / 0.15f;
            back = -0.05f * Mathf.Sin(u * Mathf.PI * 2f) * (1f - u);   // a small overshoot, then settles
        }

        c.t.localPosition = c.restPos + c.back * back + c.up * up;
        c.t.localRotation = Quaternion.AngleAxis(pitch, c.right.normalized) * c.restRot;
        Show(c, visible);

        if (c.shown < 0.85f && p >= 0.85f) Vfx.Play(Vfx.Kind.Smoke, c.t.position, 0.15f);
        c.shown = p;
    }

    static void Show(Capsule c, bool visible)
    {
        if (c.visible == visible) return;
        c.visible = visible;
        foreach (Renderer r in c.renderers) r.enabled = visible;
    }
}

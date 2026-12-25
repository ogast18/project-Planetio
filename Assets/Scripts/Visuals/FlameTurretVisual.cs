using UnityEngine;

/// <summary>
/// Flamethrower model: plays a flame particle effect for as long as the weapon is firing, and swaps the fuel capsules
/// on top of the turret while the weapon reloads. The flame is set up here (the prefab only gives
/// the particle system): it leaves the muzzle and spreads to the width of the aim cone by the end of the turret's range.
/// While the weapon fires, the flame is kept running: if the particle system stops by itself (a swap in the middle
/// of firing), it is started again.
/// The puffs have volume: they are steered by hand so they spread along walls and wrap around solid things.
/// The weapon does the damage; it is told where the turned puffs are, so they burn too.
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

    // Light of the flame
    const float FireLightIntensity = 8f;
    const float FireLightRange = 5f;
    const float FireLightAlong = 0.4f;      // share of the range in front of the muzzle
    const float FireFlickerSpeed = 14f;
    const float FireFlicker = 0.35f;        // share of the intensity that flickers
    GlowLight fireLight;

    // Flames against solid things
    const float PuffStartRadius = 0.15f;    // metres a puff keeps clear of surfaces when it leaves the barrel
    const float PuffEndRadius = 0.7f;       // the same at the end of its life; less than it looks, so flames lick the surface
    const float HugDistance = 0.6f;         // a turned puff this close to a surface is still pulled to it
    const float HugPull = 70f;              // m/s2 towards the surface: bends the flame round corners and rocks
    const float HugSpeed = FlameSpeed * 0.7f;
    const float TurnedSpeed = FlameSpeed * 0.75f;   // fresh puffs are faster than this, so slower means "already turned"
    const float HitLifetime = 0.4f;         // seconds left after a hit, so flames do not run far along a wall
    const float PushSpeed = 12f;            // metres per second out of a surface, so nothing pops
    const float InsideStepBack = 1f;        // metres: a fast puff can end a frame inside a wall
    const float ScanInterval = 0.1f;        // seconds between searches for solid things

    readonly Collider[] obstacles = new Collider[64];
    int obstacleCount;
    float nextScan;
    ParticleSystem.Particle[] particles;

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

        fireLight = GlowLight.Add(transform, transform.position, Vfx.PlayerFire, FireLightIntensity, FireLightRange);
        fireLight.Level = 0f;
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
        var mat = Vfx.FireMaterial;
        if (mat != null)
        {
            flame.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
            Vfx.UseTile(flame, Vfx.CloudTile);
        }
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
        if (fireLight) fireLight.Level = 0f;
        if (flame) flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);   // no new flames, the ones out fade away
    }

    // The flame always leaves the muzzle the way the turret aims, whatever way the model was imported, and is kept
    // alive for as long as the weapon is firing.
    protected override void Update()
    {
        base.Update();
        if (Root == null || Weapon == null) return;
        Reload();
        if (!flame || !Weapon.IsFiring)
        {
            fireLight.Level = 0f;
            return;
        }

        Aim();
        if (!flame.isEmitting) flame.Play(true);
        LightFlame();
    }

    // Part-way along the flame, flickering.
    void LightFlame()
    {
        Vector3 from = Muzzle ? Muzzle.position : flame.transform.position;
        fireLight.transform.position = from + Root.forward * (Weapon.Range * FireLightAlong) + Vector3.up * 0.2f;
        fireLight.Level = 1f - FireFlicker * Mathf.PerlinNoise(Time.time * FireFlickerSpeed, 0.5f);
    }

    // Follows the muzzle, and fits the reach and width to what the weapon damages right now.
    void Aim()
    {
        if (Root == null) return;
        Vector3 from = Muzzle ? Muzzle.position : flame.transform.position;
        flame.transform.SetPositionAndRotation(from, Quaternion.LookRotation(Root.forward, Vector3.up));
        if (Weapon == null) return;

        float range = Mathf.Max(1f, Weapon.Range);
        float lifetime = range / FlameSpeed;
        var main = flame.main;
        main.startLifetime = lifetime;
        main.maxParticles = Mathf.CeilToInt(FlameRate * range / FlameSpeed) + 8;

        var shape = flame.shape;
        shape.angle = Mathf.Min(Weapon.CurrentConeAngle * 0.5f, 80f);
    }

    // ---- Flames against solid things ------------------------------------------

    // Not tied to IsFiring: the flames still out after firing stops must not pass through walls either.
    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (!flame || Weapon == null || dt <= 0f) return;
        Weapon.SideFlames.Clear();
        if (flame.particleCount == 0) return;

        Vector3 from = Muzzle ? Muzzle.position : flame.transform.position;
        if (Time.time >= nextScan) FindObstacles(from);
        if (obstacleCount == 0) return;

        int max = flame.main.maxParticles;
        if (particles == null || particles.Length < max) particles = new ParticleSystem.Particle[max];
        int count = flame.GetParticles(particles);

        bool changed = false;
        for (int i = 0; i < count; i++)
        {
            ParticleSystem.Particle p = particles[i];
            if (p.startLifetime <= 0f) continue;
            float radius = Mathf.Lerp(PuffStartRadius, PuffEndRadius, 1f - p.remainingLifetime / p.startLifetime);

            bool moved = false;
            for (int j = 0; j < obstacleCount; j++)
                moved |= FlowAround(ref p, obstacles[j], radius, from.y, dt);

            if (p.velocity.sqrMagnitude < TurnedSpeed * TurnedSpeed) Weapon.SideFlames.Add(p.position);
            if (!moved) continue;
            particles[i] = p;
            changed = true;
        }
        if (changed) flame.SetParticles(particles, count);
    }

    // Solid things near the flame that are tall enough to be in its way (the ground and low things are not).
    void FindObstacles(Vector3 from)
    {
        nextScan = Time.time + ScanInterval;
        int n = Physics.OverlapSphereNonAlloc(from, Mathf.Max(1f, Weapon.Range) + 2f, obstacles, ~0, QueryTriggerInteraction.Ignore);
        obstacleCount = 0;
        for (int i = 0; i < n; i++)
        {
            Collider c = obstacles[i];
            if (c.bounds.max.y >= from.y && Weapon.StopsFlames(c)) obstacles[obstacleCount++] = c;
        }
    }

    // Keeps one puff out of one collider and turns it along the surface. True if the puff was changed.
    static bool FlowAround(ref ParticleSystem.Particle p, Collider c, float radius, float height, float dt)
    {
        if (!c || !c.enabled || !c.gameObject.activeInHierarchy) return false;   // broken since the last search

        Vector3 q = p.position;
        q.y = height;
        float reach = radius + HugDistance;
        Bounds bounds = c.bounds;
        if (bounds.SqrDistance(q) > reach * reach) return false;

        // Collider.ClosestPoint does not work on these two, so their box has to do.
        bool exact = c is MeshCollider mesh ? mesh.convex : !(c is TerrainCollider);
        Vector3 closest = exact ? c.ClosestPoint(q) : bounds.ClosestPoint(q);
        Vector3 velocity = p.velocity;
        Vector3 normal;

        if ((q - closest).sqrMagnitude < 0.0001f)   // inside: look from where the puff came from
        {
            Vector3 travel = new Vector3(velocity.x, 0f, velocity.z).normalized;
            Vector3 behind = q - travel * InsideStepBack;
            closest = exact ? c.ClosestPoint(behind) : bounds.ClosestPoint(behind);
            normal = behind - closest;
            normal.y = 0f;
            if (normal.sqrMagnitude < 0.0001f)
            {
                // Deep inside the box of a hollow mesh says nothing about where its surface is.
                if (!exact) return false;
                normal = -travel;
                closest = q;
            }
        }
        else
        {
            normal = q - closest;
            normal.y = 0f;
        }
        if (normal.sqrMagnitude < 0.0001f) return false;   // straight above or below the puff: not in its way
        normal.Normalize();

        float distance = Vector3.Dot(q - closest, normal);   // negative when the puff has gone past the surface
        if (distance < radius)
        {
            p.position += normal * Mathf.Min(radius - distance, PushSpeed * dt);

            float into = Vector3.Dot(velocity, normal);
            if (into < 0f)
            {
                Vector3 tangent = velocity - normal * into;
                // Head-on there is no way along the surface to keep, so half go left and half go right.
                if (tangent.x * tangent.x + tangent.z * tangent.z <= 0.06f * velocity.sqrMagnitude)
                    tangent = new Vector3(normal.z, 0f, -normal.x) * ((p.randomSeed & 1) == 0 ? 1f : -1f);
                else
                    tangent.y *= 0.5f;
                p.velocity = tangent.normalized * HugSpeed;

                if (p.remainingLifetime > HitLifetime)
                {
                    // Same share of life used as before, or colour and size would jump.
                    p.startLifetime *= HitLifetime / p.remainingLifetime;
                    p.remainingLifetime = HitLifetime;
                }
            }
            return true;
        }

        if (distance >= reach || velocity.sqrMagnitude >= TurnedSpeed * TurnedSpeed) return false;
        p.velocity = (velocity - normal * (HugPull * dt)).normalized * HugSpeed;
        return true;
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

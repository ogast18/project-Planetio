using UnityEngine;

/// <summary>
/// Flying hull: hovers with a gentle bob, banks into sideways motion and pitches with speed. The four thrusters
/// turn to point where the stick points, and swing back to face forward as the hull rotates to that direction.
/// The lift fans spin, and the exhaust flames always blow out of the back of each thruster.
/// </summary>
public class FlyingHullVisual : HullVisual
{
    [Header("Body (the part that tilts and bobs)")]
    [Tooltip("Usually the model's root object, so the whole hull including the thrusters tilts together")]
    [SerializeField] Transform bodyRoot;
    [SerializeField] float maxRoll = 22f;
    [SerializeField] float maxPitch = 12f;
    [SerializeField] float tiltPerSpeed = 1.5f;     // degrees per m/s
    [SerializeField] float tiltSmooth = 8f;
    [SerializeField] float bobAmplitude = 0.06f;
    [SerializeField] float bobSpeed = 2.5f;

    [Header("Thrusters (they swivel)")]
    [Tooltip("The four Thruster pivot objects. They all turn around the vertical axis")]
    [SerializeField] Transform[] thrusterPivots;
    [SerializeField] float thrusterTurnSpeed = 300f;   // degrees per second
    [Tooltip("The stick has to be pushed this far before the thrusters turn")]
    [SerializeField, Range(0f, 1f)] float stickDeadZone = 0.15f;

    [Header("Lift fans (they spin)")]
    [SerializeField] Transform[] fans;
    [SerializeField] float fanSpeed = 900f;            // degrees per second at full speed
    [SerializeField] bool invertFan;

    [Header("Thruster direction fixes (only if they point the wrong way)")]
    [Tooltip("Extra turn of the thrusters in degrees. 180 turns them round if they sit backwards")]
    [SerializeField] float thrusterAngleOffset = 0f;
    [Tooltip("Tick this if the thrusters swing the wrong way when you push the stick")]
    [SerializeField] bool invertThrusterTurn;

    [Header("Exhaust flames (optional)")]
    [Tooltip("One particle system per thruster, as children of the thruster pivots. They are aimed to blow out of the back")]
    [SerializeField] ParticleSystem[] exhausts;
    [Tooltip("Tick this if the flames blow out of the front instead of the back")]
    [SerializeField] bool flipExhaust;
    [SerializeField] float idleRate = 8f;
    [SerializeField] float maxRate = 50f;
    [SerializeField] float speedForMaxRate = 8f;

    [Header("Flame shape (set on every exhaust particle system when the hull spawns)")]
    [Tooltip("Lets this script set the flame's size, speed, shape and colours. Untick it to keep your own particle settings")]
    [SerializeField] bool controlFlameShape = true;
    [Tooltip("How far the flame reaches at full speed, in the model's own metres (it scales with the hull)")]
    [SerializeField] float flameLength = 0.9f;
    [Tooltip("How thick the flame is, in the model's own metres")]
    [SerializeField] float flameThickness = 0.28f;
    [SerializeField] float flameLifetime = 0.22f;
    [Tooltip("How much the flame widens, in degrees. Small = a tight jet")]
    [SerializeField, Range(0f, 30f)] float flameSpread = 2f;
    [SerializeField] Color flameCoreColor = new Color(1f, 0.95f, 0.6f);
    [SerializeField] Color flameMidColor = new Color(1f, 0.45f, 0.1f);
    [SerializeField] Color flameEndColor = new Color(0.8f, 0.15f, 0.05f);

    [Header("Debug")]
    [Tooltip("Ignores the stick and turns the thrusters by the angle below, to check that they swivel. Use it in Play Mode")]
    [SerializeField] bool useTestThrusterAngle;
    [SerializeField, Range(-180f, 180f)] float testThrusterAngle;

    VehicleController vehicle;
    Quaternion bodyStartRot;
    Vector3 bodyStartPos;

    Quaternion[] pivotStart;
    Vector3[] pivotAxis;
    Vector3[] fanAxis;
    Quaternion[] fanStart;
    float thrusterYaw;      // how far the thrusters are turned from straight ahead, degrees (+ = right)
    float fanAngle;

    // Anything left empty is found by name: Fly_Root, Thruster_*, Fan_*, and a particle system under each Exhaust_*.
    protected override void Awake()
    {
        base.Awake();

        if (!bodyRoot) bodyRoot = FindChildContaining("Fly_Root");
        if (thrusterPivots == null || thrusterPivots.Length == 0) thrusterPivots = FindChildrenStartingWith("Thruster_");
        if (fans == null || fans.Length == 0) fans = FindChildrenStartingWith("Fan_");
        if (exhausts == null || exhausts.Length == 0)
        {
            var found = new System.Collections.Generic.List<ParticleSystem>();
            foreach (Transform t in FindChildrenStartingWith("Exhaust_"))
            {
                ParticleSystem ps = t.GetComponentInChildren<ParticleSystem>(true);
                if (ps) found.Add(ps);
            }
            exhausts = found.ToArray();
        }

        if (!bodyRoot) return;
        bodyStartRot = bodyRoot.localRotation;
        bodyStartPos = bodyRoot.localPosition;
    }

    public override void Initialize(Transform vehicleRoot)
    {
        base.Initialize(vehicleRoot);
        vehicle = Root.GetComponent<VehicleController>();

        // Rest poses, and the vehicle's up direction in each part's parent space, so everything turns around the
        // right axis whatever way the model was imported.
        int n = thrusterPivots != null ? thrusterPivots.Length : 0;
        pivotStart = new Quaternion[n];
        pivotAxis = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            if (!thrusterPivots[i]) continue;
            pivotStart[i] = thrusterPivots[i].localRotation;
            pivotAxis[i] = ParentSpaceAxis(thrusterPivots[i], Root.up);
        }

        string report = $"FlyingHullVisual: found {n} thrusters (expected 4), {(fans != null ? fans.Length : 0)} fans (4) and {(exhausts != null ? exhausts.Length : 0)} exhaust flames.";
        if (n == 0) Debug.LogWarning(report, this);
        else Debug.Log(report, this);

        SetUpFlames();

        int m = fans != null ? fans.Length : 0;
        fanStart = new Quaternion[m];
        fanAxis = new Vector3[m];
        for (int i = 0; i < m; i++)
        {
            if (!fans[i]) continue;
            fanStart[i] = fans[i].localRotation;
            fanAxis[i] = ParentSpaceAxis(fans[i], Root.up);
        }

        GroundMarks.AddDust(this, Root, HullRadius);
    }

    // Puts each flame exactly on its exhaust point, pointing out of the nozzle, and (optionally) gives it a thick,
    // tight shape. The flame is a child of the thruster and simulates in local space, so it keeps its shape and stays
    // stuck to the nozzle however the hull moves, turns or swivels the thruster.
    void SetUpFlames()
    {
        if (exhausts == null) return;

        foreach (ParticleSystem ps in exhausts)
        {
            if (!ps) continue;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            Transform t = ps.transform;
            Transform parent = t.parent;                         // the Exhaust_ object, at the end of the nozzle
            Transform pivot = parent ? parent.parent : null;     // the Thruster_ object, at the middle of the nacelle

            // The flame blows away from the middle of the nacelle, out of the nozzle. Working it out from where the
            // exhaust point sits means it is right whichever way the model was imported or turned.
            Vector3 outWorld = -Root.forward;
            if (parent && pivot && (parent.position - pivot.position).sqrMagnitude > 1e-6f)
                outWorld = (parent.position - pivot.position).normalized;
            if (flipExhaust) outWorld = -outWorld;

            Vector3 outLocal = parent ? parent.InverseTransformDirection(outWorld) : outWorld;
            Vector3 upLocal = parent ? parent.InverseTransformDirection(Root.up) : Root.up;

            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.LookRotation(outLocal, upLocal);
            if (controlFlameShape) t.localScale = Vector3.one;

            var main = ps.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            if (controlFlameShape) ShapeFlame(ps);

            ps.Play();
        }
    }

    void ShapeFlame(ParticleSystem ps)
    {
        var main = ps.main;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;   // grows and shrinks with the hull
        main.startLifetime = flameLifetime;
        main.startSpeed = flameLength / Mathf.Max(0.01f, flameLifetime);
        main.startSize = flameThickness;
        main.startColor = Color.white;                            // the colour comes from Color over Lifetime below
        main.gravityModifier = 0f;
        main.maxParticles = 300;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = flameSpread;
        shape.radius = flameThickness * 0.15f;
        shape.position = Vector3.zero;
        shape.rotation = Vector3.zero;
        shape.scale = Vector3.one;

        var colour = ps.colorOverLifetime;
        colour.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(flameCoreColor, 0f), new GradientColorKey(flameMidColor, 0.5f), new GradientColorKey(flameEndColor, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.5f), new GradientAlphaKey(0f, 1f) });
        colour.color = new ParticleSystem.MinMaxGradient(gradient);

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.25f)));   // tapers to the tip

        var velocity = ps.velocityOverLifetime;
        velocity.enabled = false;

        Material mat = Vfx.FireMaterial;
        if (mat == null) return;
        ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
        Vfx.UseTile(ps, Vfx.GlowTile);
    }

    static Vector3 ParentSpaceAxis(Transform t, Vector3 worldAxis)
    {
        Vector3 a = t.parent ? t.parent.InverseTransformDirection(worldAxis) : worldAxis;
        return a.normalized;
    }

    protected override void Tick(float dt)
    {
        TiltAndBob(dt);
        TurnThrusters(dt);
        SpinFans(dt);
        DriveExhaust();
    }

    void TiltAndBob(float dt)
    {
        if (!bodyRoot) return;

        float roll = Mathf.Clamp(-LocalVelocity.x * tiltPerSpeed, -maxRoll, maxRoll);   // bank into the move
        float pitch = Mathf.Clamp(LocalVelocity.z * tiltPerSpeed, -maxPitch, maxPitch); // nose down when going forward
        Quaternion target = bodyStartRot * Quaternion.Euler(pitch, 0f, roll);
        bodyRoot.localRotation = Quaternion.Slerp(bodyRoot.localRotation, target, 1f - Mathf.Exp(-tiltSmooth * dt));
        bodyRoot.localPosition = bodyStartPos + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobAmplitude);
    }

    // The thrusters aim at the stick direction. The hull is still turning towards it, so the angle between the
    // hull's heading and the stick shrinks to zero and the thrusters end up facing forward again.
    void TurnThrusters(float dt)
    {
        float target = 0f;
        Vector2 stick = vehicle != null ? vehicle.MoveInput : Vector2.zero;
        if (stick.magnitude > stickDeadZone)
        {
            float heading = Mathf.Atan2(stick.x, stick.y) * Mathf.Rad2Deg;
            target = Mathf.DeltaAngle(Root.eulerAngles.y, heading);
        }

        if (useTestThrusterAngle) target = testThrusterAngle;
        if (invertThrusterTurn) target = -target;
        thrusterYaw = Mathf.MoveTowardsAngle(thrusterYaw, target, thrusterTurnSpeed * dt);

        if (thrusterPivots == null || pivotStart == null) return;
        for (int i = 0; i < thrusterPivots.Length; i++)
            if (thrusterPivots[i])
                thrusterPivots[i].localRotation = Quaternion.AngleAxis(thrusterYaw + thrusterAngleOffset, pivotAxis[i]) * pivotStart[i];
    }

    void SpinFans(float dt)
    {
        if (fans == null || fanStart == null) return;

        float speed01 = Mathf.Clamp01(LocalVelocity.magnitude / Mathf.Max(0.01f, speedForMaxRate));
        float deg = fanSpeed * (0.4f + 0.6f * speed01) * dt;
        fanAngle = Mathf.Repeat(fanAngle + (invertFan ? -deg : deg), 360f);

        for (int i = 0; i < fans.Length; i++)
            if (fans[i]) fans[i].localRotation = Quaternion.AngleAxis(fanAngle, fanAxis[i]) * fanStart[i];
    }

    // The flames are children of the thrusters, so they already follow every swivel. All that is left is how strong
    // they burn: longer and denser the faster the hull goes.
    void DriveExhaust()
    {
        if (exhausts == null || exhausts.Length == 0) return;

        float t = Mathf.Clamp01(LocalVelocity.magnitude / Mathf.Max(0.01f, speedForMaxRate));
        float rate = Mathf.Lerp(idleRate, maxRate, t);

        if (controlFlameShape)
        {
            // Enough particles that they overlap into one solid flame, however short it is.
            float speed = flameLength / Mathf.Max(0.01f, flameLifetime);
            rate = Mathf.Max(rate, speed / Mathf.Max(0.02f, flameThickness * 0.4f));
        }

        foreach (ParticleSystem ps in exhausts)
        {
            if (!ps) continue;
            if (!ps.isPlaying) ps.Play();

            var e = ps.emission;
            e.rateOverTime = rate;

            if (controlFlameShape)
            {
                var main = ps.main;
                main.startLifetime = flameLifetime * Mathf.Lerp(0.5f, 1f, t);   // shorter flame when idling
            }
        }
    }
}

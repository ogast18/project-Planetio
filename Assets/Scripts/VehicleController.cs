using UnityEngine;
using UnityEngine.InputSystem;

// Basic hull (3D version): car-like movement on the ground plane (X/Z).
// The nose of the hull is local +Z. Stick up = world +Z (screen up), stick right = world +X.
// The hull can only turn while it is rolling. It prefers driving forward: it only
// reverses when the stick points inside a narrow cone straight behind the hull.
// All numbers (movement, health, armor) come from the HullStats asset at the chosen level.
// The hull's Movement Type changes how it drives:
//   Wheeled: as described above.
//   Tracked: the same, but it can turn while standing still.
//   Flying:  it moves in the direction the stick points, without turning; the hull just slowly rotates that way.
[RequireComponent(typeof(Rigidbody))]
public class VehicleController : MonoBehaviour
{
    [Header("Stats")]
    public HullStats stats;              // drag the hull's stats asset here (e.g. BasicHull)
    [Range(1, HullStats.MaxLevel)] public int level = 1;

    [Header("Input")]
    public VirtualStick moveStick;       // drag the MoveZone object here

    // Final input used by the physics (length 0..1): the stick, or WASD as an editor fallback.
    public Vector2 MoveInput { get; set; }

    // Set by the hangar preview, which feeds MoveInput itself: the stick and the keyboard are then ignored.
    [System.NonSerialized] public bool externalInput;

    Rigidbody rb;
    Health health;
    HullStats.Resolved h;   // this frame's stats (level applied)

    public float MaxSpeed => h.maxSpeed;   // forward top speed at the current level
    AudioSource engine;     // the hull's engine loop, if it has one
    float yaw;          // our own heading in degrees (0 = facing +Z). Collisions can't change it.
    bool reversing;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        health = GetComponent<Health>();
        DamageSmoke.Attach(health, 1f, 0.8f);
        if (health != null) health.Damaged += OnDamaged;

        // Set here so you don't have to configure the Rigidbody by hand.
        rb.useGravity = false;
        rb.constraints = RigidbodyConstraints.FreezePositionY
                       | RigidbodyConstraints.FreezeRotationX
                       | RigidbodyConstraints.FreezeRotationZ;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        rb.linearDamping = 0f;
        rb.angularDamping = 0f;

        // The hull of the chosen loadout replaces the scene's one (only if it is built and in the registry).
        HullStats chosen = Progression.Loadout<HullStats>(GameSession.Loadout.hull, out int chosenLevel);
        if (chosen != null) { stats = chosen; level = chosenLevel; }

        if (stats == null)
            Debug.LogError("VehicleController has no HullStats assigned, so the vehicle cannot move.", this);
        RefreshStats();
    }

    // On every enable, not only in Awake: BasePlacement turns the vehicle towards the door while this is off,
    // and an old heading would snap it back in one physics step.
    void OnEnable() { yaw = transform.eulerAngles.y; }

    void OnDestroy()
    {
        if (health != null) health.Damaged -= OnDamaged;
    }

    void OnDamaged(float amount)
    {
        Audio.Play(SoundBank.Instance.vehicleHit, transform.position);
        Haptics.Pulse(25);
    }

    void Update()
    {
        RefreshStats();   // every frame, so changing the level or the asset in Play Mode is live
        ReadInput();

        // Checked every frame because the hangar swaps hulls on this same vehicle.
        AudioClip clip = stats != null ? stats.engineLoop : null;
        if (engine == null && clip != null)
        {
            engine = gameObject.AddComponent<AudioSource>();
            engine.loop = true;
            engine.spatialBlend = 0f;   // 2D like every other sound: the camera is high above the action
        }
        if (engine != null && engine.clip != clip)
        {
            engine.clip = clip;
            if (clip != null) engine.Play(); else engine.Stop();
        }
        if (engine != null && clip != null)
        {
            // Idle is a low, quiet rumble; full speed revs higher and louder.
            float speed01 = h.maxSpeed > 0f ? Mathf.Clamp01(rb.linearVelocity.magnitude / h.maxSpeed) : 0f;
            engine.pitch = Mathf.Lerp(0.8f, 1.25f, speed01);
            engine.volume = stats.engineVolume * Mathf.Lerp(0.5f, 1f, speed01) * Audio.SfxVolume;
        }
    }

    // Reads the stats for the current level and gives the Health its max health and armor.
    void RefreshStats()
    {
        if (stats == null) return;
        h = stats.AtLevel(level);
        if (health != null) health.Configure(h.maxHealth, h.armorPercent);
    }

    // The move stick wins when touched; WASD / arrow keys stay as an editor fallback.
    void ReadInput()
    {
        if (externalInput) return;
        Vector2 stick = moveStick != null ? moveStick.Value : Vector2.zero;
        Vector2 keys = ReadKeyboard();
        MoveInput = stick.sqrMagnitude > 0.0001f ? stick : keys;
    }

    Vector2 ReadKeyboard()
    {
        var kb = Keyboard.current;
        if (kb == null) return Vector2.zero;

        Vector2 v = Vector2.zero;
        if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v.y += 1f;
        if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v.y -= 1f;
        if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) v.x += 1f;
        if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) v.x -= 1f;

        return v.normalized;
    }

    static Vector3 Forward(float yawDegrees)
    {
        float r = yawDegrees * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r));
    }

    void FixedUpdate()
    {
        if (stats == null) return;

        float dt = Time.fixedDeltaTime;
        float mag = Mathf.Clamp01(MoveInput.magnitude);

        if (stats.movementType == HullMovementType.Flying)
        {
            reversing = false;
            DriveFlying(dt, mag);
            return;
        }

        // Current speed along the facing direction (before turning this step).
        Vector3 forward = Forward(yaw);
        Vector3 vel = rb.linearVelocity;
        float currentFwdSpeed = Vector3.Dot(vel, forward);

        float targetSpeed = 0f;

        if (mag > 0.01f)
        {
            // Direction the stick points, as a heading (0 = +Z, 90 = +X).
            float targetYaw = Mathf.Atan2(MoveInput.x, MoveInput.y) * Mathf.Rad2Deg;
            float deltaFwd = Mathf.Abs(Mathf.DeltaAngle(yaw, targetYaw));

            // Reverse only if the stick points inside the cone straight behind the hull,
            // otherwise always drive forward (so a stand-still turn goes forward on both sides).
            // The margin only applies while rolling, so a fresh push from a stop decides cleanly.
            float reverseThreshold = 180f - h.reverseConeAngle * 0.5f;
            float margin = Mathf.Abs(currentFwdSpeed) > 1f ? h.reverseSwitchMargin : 0f;
            if (!reversing && deltaFwd > reverseThreshold + margin) reversing = true;
            else if (reversing && deltaFwd < reverseThreshold - margin) reversing = false;

            // When reversing, the BACK of the hull should point at the stick direction.
            float desiredYaw = reversing ? targetYaw + 180f : targetYaw;
            float delta = Mathf.DeltaAngle(yaw, desiredYaw);

            // Turn only as much as we are rolling: no speed, no turning.
            // Tracked hulls are the exception: they can pivot on the spot.
            float turnFactor = stats.movementType == HullMovementType.Tracked
                ? 1f
                : Mathf.Clamp01(Mathf.Abs(currentFwdSpeed) / h.fullTurnSpeed);
            yaw = Mathf.MoveTowardsAngle(yaw, desiredYaw, h.turnSpeed * turnFactor * dt);

            // Throttle: full when aligned, never below minDrive so it can always start moving and turn.
            float alignment = Mathf.Max(h.minDrive, Mathf.Cos(delta * Mathf.Deg2Rad));
            float topSpeed = reversing ? -h.maxReverseSpeed : h.maxSpeed;
            if (MudZone.IsMud(rb.position)) topSpeed *= h.mudSpeedMultiplier;   // mud slows wheels and tracks
            targetSpeed = topSpeed * mag * alignment;
        }

        // Apply our heading and ignore any spin that collisions tried to add.
        rb.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
        rb.angularVelocity = Vector3.zero;

        // Forward and side directions from the new heading (side = right-hand side seen from above).
        forward = Forward(yaw);
        Vector3 side = new Vector3(forward.z, 0f, -forward.x);

        Vector3 flat = new Vector3(vel.x, 0f, vel.z);
        float fwdSpeed = Vector3.Dot(flat, forward);
        float sideSpeed = Vector3.Dot(flat, side);

        // Accelerate or brake along the facing direction, and bleed off sideways slide.
        fwdSpeed = Mathf.MoveTowards(fwdSpeed, targetSpeed, h.acceleration * dt);
        sideSpeed = Mathf.Lerp(sideSpeed, 0f, h.sideGrip * dt);

        rb.linearVelocity = forward * fwdSpeed + side * sideSpeed;
    }

    // Flying hull: the stick sets the direction of travel directly. The hull rotates slowly towards that
    // direction, but its heading has no effect on where it goes. Speeding up along the stick direction uses
    // "acceleration"; sideways drift fades with "sideGrip" (low = icy); letting go slows it with "releaseDeceleration".
    // Mud does not slow it: a flying hull hovers over it.
    void DriveFlying(float dt, float mag)
    {
        Vector3 vel = rb.linearVelocity;
        Vector3 flat = new Vector3(vel.x, 0f, vel.z);

        Vector3 dir = Vector3.zero;
        if (mag > 0.01f)
        {
            dir = new Vector3(MoveInput.x, 0f, MoveInput.y).normalized;
            float targetYaw = Mathf.Atan2(MoveInput.x, MoveInput.y) * Mathf.Rad2Deg;
            yaw = Mathf.MoveTowardsAngle(yaw, targetYaw, h.turnSpeed * dt);
        }

        rb.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
        rb.angularVelocity = Vector3.zero;

        if (mag > 0.01f)
        {
            float along = Vector3.Dot(flat, dir);
            Vector3 across = flat - dir * along;

            along = Mathf.MoveTowards(along, h.maxSpeed * mag, h.acceleration * dt);
            across = Vector3.Lerp(across, Vector3.zero, h.sideGrip * dt);

            flat = dir * along + across;
        }
        else
        {
            flat = Vector3.MoveTowards(flat, Vector3.zero, h.releaseDeceleration * dt);
        }

        rb.linearVelocity = flat;
    }
}

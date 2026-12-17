using System.Collections.Generic;
using UnityEngine;

// Animates an enemy model's bones from code. No Animator: it is much cheaper for dozens of enemies on a low-end phone.
// Put it on the "Model" child. Bones are found by exact name under this object; any can be missing and is then skipped:
//   Warrior, Boss: Body > Chest > Head > Jaw; Chest > Arm > Fore > Hand; Body > Leg > Shin > Foot   (see LeggedGait)
//   Thrower:       Body, Cannon, Wheel_L0, Wheel_L1, Wheel_R0, Wheel_R1
//   Detonator:     Body, Beacon, Wheel_L0..L2, Wheel_R0..R2
// Walking follows how far the enemy really moved (so knockback and mud look right), not what the AI wants.
// This class handles what all enemies share (motion, events, wheels, cannon, beacon); the legged part is LeggedGait.
public class EnemyVisual : MonoBehaviour
{
    const float SmoothRate = 12f;       // how fast the measured speed follows the real one (1/s)
    const float MaxSpeed = 12f;         // m/s: a bigger step is a teleport (pool reuse), not walking
    const float MaxYawRate = 20f;       // rad/s, same reason

    [Header("Walk (legged). Metres are for the 1.35 m Warrior; bigger models scale up by their leg length")]
    [Tooltip("Metres walked for one full step cycle (left + right step). Capped by what the legs can reach: faster walking then raises the cadence")]
    [SerializeField] internal float strideLength = 1.6f;
    [Tooltip("Speed in m/s at which the walk cycle is at full strength. Slower walks are blended with standing")]
    [SerializeField] internal float fullWalkSpeed = 1f;
    [Tooltip("Degrees the arms swing, opposite to the legs")]
    [SerializeField] internal float armSwing = 20f;
    [Tooltip("Metres the pelvis rises and falls (twice per cycle)")]
    [SerializeField] internal float bobHeight = 0.03f;
    [Tooltip("Metres the pelvis shifts sideways over the planted foot")]
    [SerializeField] internal float pelvisSway = 0.03f;
    [Tooltip("Metres the pelvis sits lower while walking, so the knees are bent")]
    [SerializeField] internal float walkCrouch = 0.05f;
    [Tooltip("Metres a foot is lifted at the highest point of its step")]
    [SerializeField] internal float footLift = 0.08f;
    [Tooltip("Degrees the chest leans forward at a fast walk")]
    [SerializeField] internal float leanDegrees = 8f;

    [Header("Wheels")]
    [Tooltip("Wheel radius in world metres (not model units)")]
    [SerializeField] float wheelRadius = 0.25f;
    [Tooltip("Metres from the centre line to each wheel row. Decides how the wheels differ when it turns")]
    [SerializeField] float halfTrack = 0.3f;

    [Header("Attack")]
    [Tooltip("Seconds the whole attack animation takes. The blow lands about 0.1 s in, the rest is follow-through and recovery")]
    [SerializeField] internal float attackTime = 0.6f;
    [Tooltip("Degrees the arms go up before a blow")]
    [SerializeField] internal float armRaise = 100f;
    [Tooltip("Metres the body lunges forward during a melee blow")]
    [SerializeField] internal float lungeDistance = 0.15f;
    [Tooltip("Metres the cannon kicks back when it fires")]
    [SerializeField] float recoilDistance = 0.2f;

    [Header("Slam windup (EnemyController.holdStill)")]
    [Tooltip("Seconds the crouch and the rise with the arms take while it stands still")]
    [SerializeField] internal float windUpTime = 0.6f;
    [Tooltip("Degrees the body leans back at the top of the windup")]
    [SerializeField] internal float windLean = 15f;

    [Header("Beacon")]
    [Tooltip("Smallest and biggest scale of the beacon, as a multiple of its normal size")]
    [SerializeField] Vector2 beaconScale = new Vector2(0.8f, 1.35f);
    [Tooltip("Pulses in radians per second: normal, and while it chases the vehicle")]
    [SerializeField] float beaconSpeed = 4f;
    [SerializeField] float beaconChaseSpeed = 12f;

    // A rest pose, and the enemy's right axis in the parent's space, so it works whatever way the model was imported.
    struct Bone
    {
        public Transform t;
        public Quaternion rot;
        public Vector3 pos, scale, right, ahead;    // ahead: one world metre forward in the parent's space
        public float side;                          // wheels: +1 left, -1 right
    }

    internal EnemyController ec;
    internal bool melee;
    internal float speed, yawRate;      // speed: m/s forward; yawRate: rad/s (both smoothed)
    internal float attack, windUp;      // attack: 1 right at the hit, falls to 0. windUp: 0..1
    internal float offset;              // per-enemy random phase
    Renderer rend;
    Health health;
    LeggedGait gait;
    Bone cannon, beacon;
    Bone[] wheels;

    Vector3 lastPos;
    float lastYaw, spinL, spinR, pulse;
    bool wasHold;

    void Awake()
    {
        ec = GetComponentInParent<EnemyController>();
        rend = GetComponentInChildren<Renderer>();
        if (ec == null || rend == null) { enabled = false; return; }
        health = ec.GetComponent<Health>();
        melee = ec.stats != null && ec.stats.attackType == EnemyStats.AttackType.Melee;

        // Rest poses are read here, before anything moves.
        var wheelList = new List<Bone>();
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Cannon") cannon = Make(t);
            else if (t.name == "Beacon") beacon = Make(t);
            else if (t.name.StartsWith("Wheel_L")) wheelList.Add(Make(t, 1f));
            else if (t.name.StartsWith("Wheel_R")) wheelList.Add(Make(t, -1f));
        }
        wheels = wheelList.ToArray();

        gait = new LeggedGait();
        if (!gait.Init(this)) gait = null;
    }

    void OnEnable()
    {
        if (ec == null) return;
        ec.Attacked += OnAttacked;
        if (health != null) health.Damaged += OnDamaged;
        // A pooled enemy that was teleported must not read the jump as a fast walk.
        lastPos = ec.transform.position;
        lastYaw = ec.transform.eulerAngles.y;
        speed = yawRate = attack = windUp = 0f;
        wasHold = false;
        offset = Random.value * Mathf.PI * 2f;  // so a group does not march in step
        if (gait != null) gait.Reset();
    }

    void OnDisable()
    {
        if (ec != null) ec.Attacked -= OnAttacked;
        if (health != null) health.Damaged -= OnDamaged;
    }

    // The damage is dealt at this moment, so the blow starts from the raised pose.
    void OnAttacked()
    {
        attack = 1f;
        if (gait != null) gait.Attacked();
    }

    void OnDamaged(float amount)
    {
        if (gait != null) gait.Flinch(amount / Mathf.Max(1f, health.maxHealth));
    }

    Bone Make(Transform t, float side = 0f)
    {
        Transform p = t.parent, root = ec.transform;
        return new Bone
        {
            t = t, rot = t.localRotation, pos = t.localPosition, scale = t.localScale, side = side,
            right = p.InverseTransformDirection(root.right).normalized,
            ahead = p.InverseTransformVector(root.forward)
        };
    }

    // Positive pitch turns the bone about the enemy's right axis (the top of a bone goes forward).
    static void Pose(in Bone b, float pitch, float ahead)
    {
        if (!b.t) return;
        b.t.localRotation = Quaternion.AngleAxis(pitch, b.right) * b.rot;
        b.t.localPosition = b.pos + b.ahead * ahead;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;   // paused

        // Real planar motion since last frame, smoothed a little. Kept up to date even when off screen.
        Transform root = ec.transform;
        Vector3 step = root.position - lastPos;
        step.y = 0f;
        lastPos = root.position;
        float yaw = root.eulerAngles.y;
        float k = 1f - Mathf.Exp(-SmoothRate * dt);
        float dist = Mathf.Clamp(Vector3.Dot(step, root.forward), -MaxSpeed * dt, MaxSpeed * dt);
        speed = Mathf.Lerp(speed, dist / dt, k);
        yawRate = Mathf.Lerp(yawRate, Mathf.Clamp(Mathf.DeltaAngle(lastYaw, yaw) * Mathf.Deg2Rad / dt, -MaxYawRate, MaxYawRate), k);
        lastYaw = yaw;
        if (gait != null) gait.Advance(dist);   // by the real distance, so planted feet do not slide

        attack = Mathf.MoveTowards(attack, 0f, dt / attackTime);
        bool hold = ec.holdStill;
        if (wasHold && !hold)   // the slam comes down from the raised arms
        {
            windUp = 0f;
            attack = 1f;
            if (gait != null) gait.Smash();
        }
        wasHold = hold;
        windUp = Mathf.MoveTowards(windUp, hold ? 1f : 0f, dt / windUpTime);

        if (!rend.isVisible) return;

        if (gait != null) gait.Pose(dt);

        Pose(cannon, 0f, -recoilDistance * attack * attack);

        if (wheels.Length > 0)
        {
            // Same maths as TrackedHullVisual: turning right makes the left side faster.
            float turn = yawRate * halfTrack;
            spinL = Mathf.Repeat(spinL + (speed + turn) / wheelRadius * Mathf.Rad2Deg * dt, 360f);
            spinR = Mathf.Repeat(spinR + (speed - turn) / wheelRadius * Mathf.Rad2Deg * dt, 360f);
            for (int i = 0; i < wheels.Length; i++)
                Pose(wheels[i], wheels[i].side > 0f ? spinL : spinR, 0f);
        }

        if (beacon.t)
        {
            pulse = Mathf.Repeat(pulse + dt * (ec.Chasing ? beaconChaseSpeed : beaconSpeed), Mathf.PI * 2f);
            beacon.t.localScale = beacon.scale * Mathf.Lerp(beaconScale.x, beaconScale.y, 0.5f + 0.5f * Mathf.Sin(pulse + offset));
        }
    }
}

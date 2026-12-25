using UnityEngine;

/// <summary>
/// Base class for every hull model. It only does looks (wheels, tracks, thrusters),
/// never movement. It measures how the vehicle actually moves (speed and turn rate), so it
/// matches whatever the movement script does.
/// </summary>
public abstract class HullVisual : MonoBehaviour
{
    [Header("Shared sockets (every hull model needs these)")]
    [SerializeField] Transform turretMount;
    [SerializeField] Transform muzzle;
    [Tooltip("Blender placeholder turret; hidden when the real turret is attached")]
    [SerializeField] GameObject placeholderTurret;

    [Header("Orientation")]
    [Tooltip("Turns the whole model around the vertical axis when it is spawned. 180 = the model came in facing backwards. 0 = no turn")]
    [SerializeField] float modelYaw = 180f;

    [Header("Lights (scaled by the graphics setting: off on LOW)")]
    [SerializeField] Color headlightColor = new Color(1f, 0.93f, 0.78f);
    [SerializeField] float headlightIntensity = 11f;
    [Tooltip("Metres")]
    [SerializeField] float headlightRange = 14f;
    [SerializeField, Range(10f, 150f)] float headlightAngle = 115f;
    [Tooltip("Degrees the headlights point down")]
    [SerializeField] float headlightPitch = 35f;
    [Tooltip("Metres in front of the hull's nose. Negative = behind it, so the light on the ground starts right at the hull")]
    [SerializeField] float headlightForward = -0.4f;
    [Tooltip("Metres above the lamps. A light right at the ground burns a white spot; from higher up it is strong near the hull and fades slowly")]
    [SerializeField] float headlightRaise = 0.7f;
    [SerializeField] Color tailLightColor = new Color(1f, 0.08f, 0.04f);
    [SerializeField] float tailLightIntensity = 1.2f;
    [SerializeField] float tailLightRange = 3f;
    [Tooltip("Colour that glowing parts spill on the ground under the hull (tier 3's cyan strips). Alpha 0 = none")]
    [SerializeField] Color accentLight = Color.clear;
    [SerializeField] float accentIntensity = 5f;
    [SerializeField] float accentRange = 3.5f;

    public Transform TurretMount => turretMount;
    public Transform Muzzle => muzzle;
    public GameObject PlaceholderTurret => placeholderTurret;
    public float ModelYaw => modelYaw;

    // measured motion of the vehicle (world units / s, in the vehicle's own directions)
    protected Transform Root { get; private set; }
    protected Vector3 LocalVelocity { get; private set; }
    protected float ForwardSpeed => LocalVelocity.z;
    protected float YawRate { get; private set; }          // rad/s, positive = turning right
    protected float Scale => Mathf.Max(0.0001f, transform.lossyScale.y);
    protected float HullRadius { get; private set; } = 1f;   // half the longer side of the hull seen from above, metres

    const float Smoothing = 20f;
    Rigidbody rb;
    Vector3 lastPos;
    float lastYaw;
    Vector3 measuredVel;
    float measuredYaw;

    // If the Turret Mount field was left empty, look for a child called "...TurretMount..." or "...Turret_Mount...".
    protected virtual void Awake()
    {
        if (turretMount == null) turretMount = FindChildContaining("TurretMount") ?? FindChildContaining("Turret_Mount");
    }

    /// <summary>First child (at any depth) whose name contains the text, or null.</summary>
    protected Transform FindChildContaining(string text)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t != transform && t.name.Contains(text)) return t;
        return null;
    }

    /// <summary>All children (at any depth) whose name starts with the text, in the order of the hierarchy.</summary>
    protected Transform[] FindChildrenStartingWith(string prefix)
    {
        var list = new System.Collections.Generic.List<Transform>();
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t != transform && t.name.StartsWith(prefix)) list.Add(t);
        return list.ToArray();
    }

    /// <summary>Called by HullVisualSlot right after the model is spawned, at rest.</summary>
    public virtual void Initialize(Transform vehicleRoot)
    {
        Root = vehicleRoot;

        // An Animator on the model would fight the scripts that drive the wheels.
        foreach (Animator an in GetComponentsInChildren<Animator>(true)) an.enabled = false;

        rb = Root.GetComponent<Rigidbody>();
        lastPos = rb ? rb.position : Root.position;
        lastYaw = (rb ? rb.rotation : Root.rotation).eulerAngles.y;
        measuredVel = LocalVelocity = Vector3.zero;
        measuredYaw = YawRate = 0f;

        AddLights();
    }

    public virtual void OnUnequip() { }

    /// <summary>The box around a hull model's meshes, without the placeholder turret, in the given space. False if it has none.</summary>
    public static bool MeshBounds(GameObject model, Transform space, GameObject skip, out Bounds b)
    {
        bool found = false;
        b = new Bounds();
        Matrix4x4 toSpace = space.worldToLocalMatrix;

        foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            if (skip != null && mf.transform.IsChildOf(skip.transform)) continue;

            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 m = toSpace * mf.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 p = m.MultiplyPoint3x4(corner);
                if (!found) { b = new Bounds(p, Vector3.zero); found = true; }
                else b.Encapsulate(p);
            }
        }
        return found;
    }

    // Headlights, tail light and accent light. The models have no lamp sockets, so the places come from the hull's size.
    // They are children of the model, so they go with it (and do not bank with a flying hull's body).
    void AddLights()
    {
        if (!MeshBounds(gameObject, Root, placeholderTurret, out Bounds b)) return;
        HullRadius = Mathf.Max(b.extents.x, b.extents.z) * Root.lossyScale.x;

        float side = b.extents.x * 0.6f;
        float lampY = b.min.y + b.size.y * 0.55f;
        Quaternion aim = Root.rotation * Quaternion.Euler(headlightPitch, 0f, 0f);
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 p = Root.TransformPoint(new Vector3(b.center.x + s * side, lampY, b.max.z)) + Root.forward * headlightForward + Vector3.up * headlightRaise;
            GlowLight.Add(transform, p, headlightColor, headlightIntensity, headlightRange, headlightAngle).transform.rotation = aim;
        }

        Vector3 tail = Root.TransformPoint(new Vector3(b.center.x, b.min.y + b.size.y * 0.5f, b.min.z)) - Root.forward * 0.15f;
        GlowLight.Add(transform, tail, tailLightColor, tailLightIntensity, tailLightRange);

        if (accentLight.a <= 0f) return;
        Vector3 under = Root.TransformPoint(new Vector3(b.center.x, b.min.y, b.center.z)) + Vector3.up * 0.35f;
        GlowLight.Add(transform, under, accentLight, accentIntensity, accentRange);
    }

    // Measured once per physics step, which is when the vehicle really moves.
    void FixedUpdate()
    {
        if (Root == null) return;
        float dt = Time.fixedDeltaTime;
        if (dt <= 0f) return;

        Vector3 pos = rb ? rb.position : Root.position;
        Quaternion rot = rb ? rb.rotation : Root.rotation;
        float yaw = rot.eulerAngles.y;

        measuredVel = Quaternion.Inverse(rot) * ((pos - lastPos) / dt);
        measuredYaw = Mathf.DeltaAngle(lastYaw, yaw) * Mathf.Deg2Rad / dt;
        lastPos = pos;
        lastYaw = yaw;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (Root == null || dt <= 0f) return;

        float k = 1f - Mathf.Exp(-Smoothing * dt);
        LocalVelocity = Vector3.Lerp(LocalVelocity, measuredVel, k);
        YawRate = Mathf.Lerp(YawRate, measuredYaw, k);

        Tick(dt);
    }

    /// <summary>Called every frame after the motion values are updated.</summary>
    protected abstract void Tick(float dt);
}

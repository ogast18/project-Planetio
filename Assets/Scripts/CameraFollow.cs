using UnityEngine;

// Smooth top-down camera (3D version) that follows the vehicle and (optionally) stays inside the map.
// Put this on the Main Camera. Works with Perspective or Orthographic projection.
[RequireComponent(typeof(Camera))]
public class CameraFollow : MonoBehaviour
{
    [Header("References")]
    public Transform target;           // drag the Vehicle here
    public MapBuilder map;             // optional: keeps the view inside the map

    [Header("View (tune these)")]
    [Range(30f, 90f)]
    public float pitch = 90f;          // 90 = straight down, lower = tilted toward the horizon
    public float distance = 22f;       // how far the camera is from the point it looks at
    public Vector2 offset = Vector2.zero; // shifts the look-at point on the ground (x, z)
    [Tooltip("Metres the view may go past the map's rectangle, to show the land around it (levels with a MapLand)")]
    public float lookBeyond = 5f;
    [Tooltip("Whole-map view with land: shifted this far towards the camera's side, to show the cliffs there")]
    public float overviewSouth = 2f;

    [Header("Feel (tune these)")]
    public float smoothTime = 0.12f;   // smaller = tighter follow, 0 = glued to the vehicle

    const float VehicleMargin = 3.5f;  // metres of ground the look-ahead leaves between the vehicle and the screen edge

    [Header("Look-ahead (tune these)")]
    [Tooltip("Metres the view always shifts towards where the turret points")]
    public float lookAhead = 2.5f;
    [Tooltip("Metres of ground to keep in view past the end of the firing cone")]
    public float lookPastCone = 3f;
    [Tooltip("Slower than the follow, so quick aiming does not swing the view. About 3x this is the time a shift takes")]
    public float lookSmoothTime = 0.55f;

    static CameraFollow main;          // for ShakeMain; a destroyed one reads as null and is found again
    Camera cam;
    Vector3 focus;                     // the point on the ground the camera looks at
    Vector3 velocity;
    bool overview;                     // placement phase: show the whole map instead of following
    float savedOrthoSize;
    float shakeAmplitude, shakeDuration, shakeLeft;
    TurretController turret;
    TurretWeapon weapon;
    Vector3 look, lookVelocity;        // the look-ahead right now

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { main = null; }

    void Awake()
    {
        cam = GetComponent<Camera>();
    }

    void Start()
    {
        if (target == null) return;
        turret = target.GetComponentInChildren<TurretController>(true);
        weapon = target.GetComponentInChildren<TurretWeapon>(true);
        focus = GetGoal();             // start exactly on the vehicle
        Apply();
    }

    void OnDestroy()
    {
        if (overview) PerformanceSettings.Overview = false;   // the level was left during base placement
    }

    // LateUpdate so the vehicle has already moved this frame.
    void LateUpdate()
    {
        if (overview)
        {
            ApplyOverview();
            return;
        }

        if (target == null) return;

        look = Vector3.SmoothDamp(look, LookAhead(), ref lookVelocity, lookSmoothTime);
        Vector3 goal = GetGoal();
        focus = smoothTime > 0f
            ? Vector3.SmoothDamp(focus, goal, ref velocity, smoothTime)
            : goal;
        Apply();
    }

    void Apply() { Apply(distance); }

    void Apply(float dist)
    {
        // Screen up = world +Z when yaw is 0, so the sticks match the screen.
        Quaternion rot = Quaternion.Euler(pitch, 0f, 0f);
        transform.rotation = rot;
        transform.position = focus - rot * Vector3.forward * dist;

        if (shakeLeft > 0f)
        {
            // Fades out linearly; Apply runs once per frame in LateUpdate.
            shakeLeft -= Time.deltaTime;
            Vector2 o = Random.insideUnitCircle * (shakeAmplitude * Mathf.Max(0f, shakeLeft) / shakeDuration);
            transform.position += new Vector3(o.x, 0f, o.y);
        }
    }

    // The shake, for effects that have no reference to the camera.
    public static void ShakeMain(float amplitude, float duration)
    {
        if (main == null) main = FindFirstObjectByType<CameraFollow>();
        if (main != null) main.Shake(amplitude, duration);
    }

    // A short random shake on the ground plane that fades to zero (used when the base lands).
    public void Shake(float amplitude, float duration)
    {
        if (duration <= 0f) return;
        shakeAmplitude = amplitude;
        shakeDuration = shakeLeft = duration;
    }

    // On: look at the whole map from above (used while the player picks where the base lands).
    // Off: back to following the target, snapped at once so there is no long slide across the map.
    public void SetOverview(bool on)
    {
        if (on == overview) return;
        if (cam == null) cam = GetComponent<Camera>();
        if (map == null) map = FindFirstObjectByType<MapBuilder>();

        if (on)
        {
            if (map == null) return;             // nothing to fit, keep the normal view
            savedOrthoSize = cam.orthographicSize;
            overview = true;
            PerformanceSettings.Overview = true;
            ApplyOverview();
            return;
        }

        overview = false;
        PerformanceSettings.Overview = false;
        cam.orthographicSize = savedOrthoSize;
        velocity = lookVelocity = look = Vector3.zero;   // the look-ahead eases in from the vehicle
        if (target == null) return;
        focus = GetGoal();
        Apply();
    }

    void ApplyOverview()
    {
        // Half of the map's height, or of its width converted to height, whichever needs more room.
        float halfH = Mathf.Max(map.Size.y * 0.5f, map.Size.x * 0.5f / cam.aspect) * 1.1f;

        focus = new Vector3(map.transform.position.x, 0f, map.transform.position.z - (map.land != null ? overviewSouth : 0f));
        if (cam.orthographic)
        {
            cam.orthographicSize = halfH;
            Apply();
        }
        else Apply(halfH / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
    }

    // How far to shift so the whole firing cone and a bit behind it are on screen. The camera only moves, it never turns.
    // The tilted view shows much less ground towards the camera (down) than away from it, so aiming down shifts the most.
    Vector3 LookAhead()
    {
        if (turret == null || weapon == null) return Vector3.zero;

        // Ground in view up, down and to the sides of the focus point.
        float up, down, side;
        if (cam.orthographic) { up = down = cam.orthographicSize; side = up * cam.aspect; }
        else
        {
            float half = cam.fieldOfView * 0.5f * Mathf.Deg2Rad, tilt = pitch * Mathf.Deg2Rad;
            float height = distance * Mathf.Sin(tilt), back = distance * Mathf.Cos(tilt);
            up = height / Mathf.Tan(tilt - half) - back;
            down = back - height / Mathf.Tan(tilt + half);
            side = distance * Mathf.Tan(half) * cam.aspect;
        }

        float a = turret.Angle * Mathf.Deg2Rad;
        return new Vector3(Shift(Mathf.Sin(a), side, side), 0f, Shift(Mathf.Cos(a), up, down));
    }

    // One axis: the fixed look-ahead, or more if the cone's end would be off screen, but never so much that the vehicle
    // comes near the opposite edge.
    float Shift(float aim, float ahead, float behind)
    {
        float view = aim >= 0f ? ahead : behind, room = aim >= 0f ? behind : ahead;
        float size = Mathf.Abs(aim);
        // How far the cone reaches along this axis: its nearer side counts, not only its middle.
        float off = Mathf.Max(0f, Mathf.Acos(Mathf.Min(1f, size)) - turret.Current.coneAngle * 0.5f * Mathf.Deg2Rad);
        float reach = weapon.Range * Mathf.Cos(off) + lookPastCone;
        return Mathf.Sign(aim) * Mathf.Min(Mathf.Max(lookAhead * size, reach - view), room - VehicleMargin);
    }

    Vector3 GetGoal()
    {
        Vector3 goal = new Vector3(target.position.x + offset.x + look.x, 0f, target.position.z + offset.y + look.z);

        if (map != null)
        {
            // Half of what the camera sees on the ground, in world units
            // (exact when looking straight down, a close estimate when tilted).
            float halfH = cam.orthographic
                ? cam.orthographicSize
                : distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float halfW = halfH * cam.aspect;

            Vector3 c = map.transform.position;
            float beyond = map.land != null ? lookBeyond : 0f;
            float maxX = Mathf.Max(0f, map.Size.x * 0.5f + beyond - halfW);
            float maxZ = Mathf.Max(0f, map.Size.y * 0.5f + beyond - halfH);

            goal.x = Mathf.Clamp(goal.x, c.x - maxX, c.x + maxX);
            goal.z = Mathf.Clamp(goal.z, c.z - maxZ, c.z + maxZ);
        }

        return goal;
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The live 3D part of the HANGAR page: a small stage with the level's ground, the real player vehicle and the real
// player base, filmed by its own camera that fills a rectangle of the menu UI.
// Put it on the same object as MainMenu and drag in the three assets below. The stage is built the first time it is
// shown and switched off whole (no rendering, no scripts) whenever the hangar's 3D pages are not on screen.
//   Hull page:   the vehicle drives a slow circle, the camera follows it.
//   Turret page: the vehicle stands still, the camera orbits it; a FireButton makes the real turret shoot.
//   Base page:   the base stands on the ground, the camera orbits it.
// Dragging over the view turns it (sideways) and tilts it (up and down, as low as the ground); the animation stays still for a while after the finger lifts, then speeds up again.
public class HangarPreview : MonoBehaviour
{
    [Header("Assets")]
    [SerializeField] GameObject vehiclePrefab;       // Assets/Prefabs/Player/PlayerVehicle
    [SerializeField] GameObject basePrefab;          // Assets/Prefabs/Player/PlayerBase
    [SerializeField, Tooltip("The same material the game's MapBuilder uses (MapBase)")] Material groundMaterial;

    [Header("Stage")]
    [SerializeField, Tooltip("Far from the menu camera, and from the future planets 3D")] Vector3 stagePosition = new Vector3(500f, 0f, 0f);
    [SerializeField] Vector2 groundSize = new Vector2(40f, 40f);
    [SerializeField] Color backgroundColor = new Color(0.08f, 0.1f, 0.14f);

    [Header("Camera")]
    [SerializeField, Range(20f, 80f)] float fieldOfView = 40f;
    [SerializeField, Range(5f, 45f), Tooltip("Degrees the camera looks down. Low = cinematic")] float pitch = 20f;
    [SerializeField, Tooltip("Degrees per second the model seems to turn clockwise (seen from above)")] float rotationSpeed = 12f;
    [SerializeField, Tooltip("Where the orbit starts (180 = looking at the front of the model)")] float startYaw = 150f;
    [SerializeField, Tooltip("Height of the point the camera looks at")] float lookHeight = 0.5f;
    [SerializeField] float vehicleDistance = 4f;
    [SerializeField] float baseDistance = 9f;
    [SerializeField, Tooltip("Hull page: distance to the driving vehicle")] float followDistance = 4.5f;
    [SerializeField, Tooltip("Hull page: smaller = tighter follow")] float followSmoothTime = 0.15f;

    [Header("Hull page test drive")]
    [SerializeField, Tooltip("Radius of the circle the vehicle drives (the input is scaled so every hull drives the same circle)")] float driveRadius = 7f;
    [SerializeField, Tooltip("Degrees per second the driving direction turns clockwise")] float driveTurnRate = 25f;

    [Header("Touch")]
    [SerializeField, Tooltip("Degrees the view turns for a drag across the whole screen width")] float dragDegrees = 300f;
    [SerializeField, Tooltip("Smaller = the view follows the finger more tightly")] float dragSmoothTime = 0.12f;
    [SerializeField, Tooltip("After the finger lifts, the model stays still this long before its animation starts again")] float holdSeconds = 5f;
    [SerializeField, Tooltip("Seconds the animation takes to speed back up")] float resumeTime = 1f;
    [SerializeField, Range(30f, 89f), Tooltip("Highest a vertical drag can lift the camera, in degrees looking down")] float maxPitch = 80f;
    [SerializeField, Tooltip("Lowest the camera can go above the ground, in metres (a vertical drag goes down to here)")] float groundClearance = 0.15f;

    enum Mode { None, Hull, Turret, Base }
    Mode mode;

    GameObject stage;
    Transform camTransform;
    Camera cam;
    VehicleController vehicle;
    TurretController turret;
    TurretWeapon weapon;
    Rigidbody vehicleBody;
    PlayerBase playerBase;
    bool buildFailed;

    RectTransform viewArea;
    readonly Vector3[] corners = new Vector3[4];
    Rect lastRect;

    float orbitYaw, driveAngle;   // orbitYaw is the camera yaw on every page (the hull page starts at 0)
    Vector3 focus, focusVelocity;
    bool snapCamera;

    float yawTarget, yawVelocity;   // where the (smoothed) camera yaw wants to be; the finger and the auto-orbit move it
    float auto = 1f;                // 0..1: how much of the animation runs (0 = standing still)
    float pitchTarget, pitchNow, pitchVelocity;   // same for the camera's look-down angle (vertical drags)
    float holdUntil, lastX, lastY;
    bool dragging;
    PointerEventData pointerData;   // reused by OverControl, so a press allocates nothing
    readonly List<RaycastResult> hits = new List<RaycastResult>();

    // ---- API (called by MainMenu, on clicks only) ----------------------------------

    // The UI rectangle the 3D view fills. The camera's viewport follows it, so any screen shape or safe area works.
    public void SetViewArea(RectTransform area) { viewArea = area; }

    // True when a screen point is over the 3D view (the menu uses this to leave drags there to the preview).
    public bool InView(Vector2 screenPos)
    {
        return mode != Mode.None && viewArea != null && RectTransformUtility.RectangleContainsScreenPoint(viewArea, screenPos, null);   // overlay canvas: no camera
    }

    // The turret shoots while this button is held (null = never; there are no enemies here, so it does not auto-fire).
    public void SetFireButton(FireButton button) { if (weapon != null) weapon.fireButton = button; }

    // A null turret or hull keeps what the vehicle already wears.
    public void ShowHull(HullStats hull, int hullLevel, TurretStats turretStats, int turretLevel)
    {
        if (Enter(Mode.Hull)) { SetVehicle(hull, hullLevel, turretStats, turretLevel); weapon.showCone = false; }   // the cone only matters on the turret page
    }

    public void ShowTurret(HullStats hull, int hullLevel, TurretStats turretStats, int turretLevel)
    {
        if (Enter(Mode.Turret)) { SetVehicle(hull, hullLevel, turretStats, turretLevel); weapon.showCone = true; }
    }

    public void ShowBase(int tier, List<BaseAttribute> attributes)
    {
        if (!Enter(Mode.Base)) return;
        playerBase.tier = Mathf.Clamp(tier, 1, BaseStats.MaxTier);   // PlayerBase redraws its attribute visuals every frame
        playerBase.attributes.Clear();
        playerBase.attributes.AddRange(attributes);
    }

    // Switches the whole stage and its camera off.
    public void Hide()
    {
        mode = Mode.None;
        dragging = false;
        viewArea = null;
        if (stage != null) stage.SetActive(false);
    }

    // ---- Stage -----------------------------------------------------------------------

    bool Build()
    {
        if (stage != null) return true;
        if (buildFailed) return false;
        if (vehiclePrefab == null || basePrefab == null)
        {
            buildFailed = true;
            Debug.LogError("HangarPreview needs the vehicle prefab and the base prefab, so the hangar shows no 3D view.", this);
            return false;
        }

        // Everything is made under an inactive parent, so nothing wakes up (Awake, Start, health bars) until it is set up.
        stage = new GameObject("HangarStage");
        stage.SetActive(false);
        stage.transform.position = stagePosition;

        var ground = new GameObject("Ground");
        ground.transform.SetParent(stage.transform, false);
        var map = ground.AddComponent<MapBuilder>();
        map.size = groundSize;
        map.baseMaterial = groundMaterial;

        GameObject v = Instantiate(vehiclePrefab, stage.transform);
        Place(v.transform);
        NoWorldUI(v.GetComponent<Health>());
        vehicle = v.GetComponent<VehicleController>();
        vehicle.externalInput = true;   // no stick or WASD for the preview
        vehicleBody = v.GetComponent<Rigidbody>();
        turret = v.GetComponentInChildren<TurretController>(true);
        weapon = turret.GetComponent<TurretWeapon>();

        GameObject b = Instantiate(basePrefab, stage.transform);
        Place(b.transform);
        NoWorldUI(b.GetComponent<Health>());
        playerBase = b.GetComponent<PlayerBase>();

        var camGo = new GameObject("PreviewCamera");
        camGo.transform.SetParent(stage.transform, false);
        camTransform = camGo.transform;
        cam = camGo.AddComponent<Camera>();
        cam.depth = 10f;                                  // above the menu camera, which keeps clearing the whole screen
        cam.clearFlags = CameraClearFlags.SolidColor;     // URP draws a camera with a viewport rect into its own texture first, so this clears only that rect
        cam.backgroundColor = backgroundColor;
        cam.fieldOfView = fieldOfView;
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 120f;
        cam.enabled = false;                              // until the view rect is known
        return true;
    }

    // Centre of the stage, keeping the prefab's own height.
    static void Place(Transform t)
    {
        Vector3 p = t.localPosition;
        t.localPosition = new Vector3(0f, p.y, 0f);
        t.localRotation = Quaternion.identity;
    }

    // No health bar, no floating numbers: the world UI would draw over the menu.
    static void NoWorldUI(Health h)
    {
        h.showBar = false;
        h.showDamageNumbers = false;
        h.showHealNumbers = false;
    }

    bool Enter(Mode newMode)
    {
        if (!Build()) return false;
        if (newMode == mode) return true;

        mode = newMode;
        stage.SetActive(true);
        vehicle.gameObject.SetActive(mode != Mode.Base);
        playerBase.gameObject.SetActive(mode == Mode.Base);
        if (mode != Mode.Base) ResetVehicle();

        orbitYaw = yawTarget = mode == Mode.Hull ? 0f : startYaw;
        yawVelocity = 0f;
        pitchNow = pitchTarget = pitch;
        pitchVelocity = 0f;
        dragging = false;
        holdUntil = 0f;
        auto = 1f;
        snapCamera = true;
        return true;
    }

    // Back to a standstill. On the hull page it starts on the left of its circle, so the circle is centred on the stage.
    void ResetVehicle()
    {
        Vector3 p = stage.transform.position;
        p.y = vehicle.transform.position.y;
        if (mode == Mode.Hull)
        {
            driveAngle = vehicle.transform.eulerAngles.y;
            float a = driveAngle * Mathf.Deg2Rad;
            p -= new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a)) * driveRadius;   // the right-hand side of its heading is the circle's centre
        }
        vehicle.transform.position = p;
        vehicleBody.position = p;
        vehicleBody.linearVelocity = Vector3.zero;
        vehicle.MoveInput = Vector2.zero;
    }

    void SetVehicle(HullStats hull, int hullLevel, TurretStats turretStats, int turretLevel)
    {
        if (hull != null) { vehicle.stats = hull; vehicle.level = Mathf.Max(1, hullLevel); }
        if (turretStats != null) { turret.stats = turretStats; turret.level = Mathf.Max(1, turretLevel); }
    }

    // ---- Per frame (only while the stage is on) --------------------------------------------

    void LateUpdate()
    {
        if (mode == Mode.None) return;

        UpdateViewport();

        float dt = Time.deltaTime;
        ReadDrag(dt);
        if (mode == Mode.Hull) Drive(dt);
        else if (mode == Mode.Turret) vehicle.MoveInput = Vector2.zero;
        MoveCamera(dt);
    }

    // A drag that starts over the view (not over a button or FIRE) turns it. While the finger is down and for holdSeconds
    // after, the animation is held still; then `auto` ramps back up to 1 so it restarts smoothly.
    void ReadDrag(float dt)
    {
        Pointer p = Pointer.current;
        if (p == null) dragging = false;
        else
        {
            Vector2 pos = p.position.ReadValue();
            if (p.press.wasPressedThisFrame)
            {
                dragging = InView(pos) && !OverControl(pos);
                lastX = pos.x;
                lastY = pos.y;
                if (dragging) auto = 0f;   // the model stops at once
            }
            else if (dragging && p.press.isPressed)
            {
                yawTarget += (pos.x - lastX) / Screen.width * dragDegrees;   // finger right = camera yaw up = the near side follows the finger
                pitchTarget -= (pos.y - lastY) / Screen.width * dragDegrees;  // finger up = camera lower, same speed per pixel as sideways
                lastX = pos.x;
                lastY = pos.y;
            }
            else dragging = false;
        }

        if (dragging) holdUntil = Time.time + holdSeconds;
        bool held = dragging || Time.time < holdUntil;
        auto = Mathf.MoveTowards(auto, held ? 0f : 1f, dt / Mathf.Max(0.01f, resumeTime));
    }

    // True when the top UI element under the point is a button (or any Selectable) or the FIRE button.
    bool OverControl(Vector2 pos)
    {
        EventSystem es = EventSystem.current;
        if (es == null) return false;
        if (pointerData == null) pointerData = new PointerEventData(es);
        pointerData.position = pos;
        hits.Clear();
        es.RaycastAll(pointerData, hits);
        if (hits.Count == 0) return false;
        GameObject top = hits[0].gameObject;
        return top.GetComponentInParent<Selectable>() != null || top.GetComponentInParent<FireButton>() != null;
    }

    // Camera.rect = the view area on screen, in 0..1. Computed from the UI every frame (four corners, no allocation),
    // because the first frame after a page is built can still have an unsized canvas; the rect is only written when it changes.
    void UpdateViewport()
    {
        if (viewArea == null) { cam.enabled = false; return; }

        viewArea.GetWorldCorners(corners);   // an overlay canvas: these are screen pixels
        Rect r = Rect.MinMaxRect(Mathf.Clamp01(corners[0].x / Screen.width), Mathf.Clamp01(corners[0].y / Screen.height),
                                 Mathf.Clamp01(corners[2].x / Screen.width), Mathf.Clamp01(corners[2].y / Screen.height));
        if (r != lastRect) { cam.rect = r; lastRect = r; }
        cam.enabled = r.width > 0.01f && r.height > 0.01f;
    }

    // The input direction turns clockwise (heading grows, 90 = +X). Its length is scaled so the speed is exactly the one
    // that makes a circle of driveRadius at that turn rate, whatever the hull's top speed (a slower hull just drives a smaller one).
    void Drive(float dt)
    {
        driveAngle += driveTurnRate * auto * dt;   // auto 0 = held: no input, the vehicle brakes by its own physics
        float a = driveAngle * Mathf.Deg2Rad;
        float wanted = driveRadius * driveTurnRate * Mathf.Deg2Rad;
        float top = vehicle.stats != null ? vehicle.stats.AtLevel(vehicle.level).maxSpeed : 0f;
        float mag = top > 0.01f ? Mathf.Clamp01(wanted / top) : 0f;
        vehicle.MoveInput = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (mag * auto);
    }

    void MoveCamera(float dt)
    {
        Quaternion rot;
        float distance;
        if (mode == Mode.Hull)
        {
            Vector3 goal = vehicle.transform.position + Vector3.up * lookHeight;
            if (snapCamera) { focus = goal; focusVelocity = Vector3.zero; }
            else focus = Vector3.SmoothDamp(focus, goal, ref focusVelocity, followSmoothTime);
            // Looks along +Z like the game camera (yaw 0), so the grid shows the motion. A drag turns it; it eases back once the animation resumes.
            yawTarget = Mathf.MoveTowardsAngle(yawTarget, 0f, 90f * auto * dt);
            orbitYaw = snapCamera ? yawTarget : Mathf.SmoothDampAngle(orbitYaw, yawTarget, ref yawVelocity, dragSmoothTime);
            distance = followDistance;
        }
        else
        {
            // The camera circles the model COUNTER-clockwise seen from above (yaw goes down), which makes the model
            // appear to turn CLOCKWISE on screen.
            yawTarget -= rotationSpeed * auto * dt;
            orbitYaw = Mathf.SmoothDampAngle(orbitYaw, yawTarget, ref yawVelocity, dragSmoothTime);
            focus = stage.transform.position + Vector3.up * lookHeight;
            distance = mode == Mode.Base ? baseDistance : vehicleDistance;
        }

        // Vertical: from straight above down to just over the ground (the lowest angle is worked out from the height of the
        // point looked at, so the camera never goes under the floor). Eases back to the normal angle once the animation resumes.
        float minPitch = Mathf.Asin(Mathf.Clamp((stage.transform.position.y + groundClearance - focus.y) / distance, -1f, 1f)) * Mathf.Rad2Deg;
        pitchTarget = Mathf.Clamp(Mathf.MoveTowards(pitchTarget, pitch, 40f * auto * dt), minPitch, maxPitch);
        pitchNow = snapCamera ? pitchTarget : Mathf.Max(minPitch, Mathf.SmoothDamp(pitchNow, pitchTarget, ref pitchVelocity, dragSmoothTime));
        rot = Quaternion.Euler(pitchNow, orbitYaw, 0f);
        snapCamera = false;
        camTransform.SetPositionAndRotation(focus - rot * Vector3.forward * distance, rot);
    }
}

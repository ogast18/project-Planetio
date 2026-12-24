using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// The placement phase at the start of a level: the base and the vehicle are hidden, the camera shows the
// whole map, and the player taps where the base should land. A ghost box shows the spot (green = ok,
// red = not ok, with the reason). DEPLOY puts the base there, lets the vehicle drive out of it, and only
// then does the WaveManager start its first-wave countdown.
// Put this on an empty object in the scene. Without it the game starts as before.
public class BasePlacement : MonoBehaviour
{
    public static BasePlacement Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    [Tooltip("A transparent material for the ghost box. Empty = no box is drawn, only the text tells if the spot is ok")]
    public Material ghostMaterial;

    [Header("Landing")]
    [Tooltip("How high above its landing spot the base starts, in metres")]
    [SerializeField] float dropHeight = 18f;
    [Tooltip("Seconds the base takes to come down")]
    [SerializeField] float dropTime = 1.8f;
    [Tooltip("Seconds before touchdown when the legs start to unfold")]
    [SerializeField] float legTime = 0.7f;
    [Tooltip("Seconds the door takes to open, and again to close")]
    [SerializeField] float doorTime = 1f;
    [Tooltip("Seconds the vehicle takes to drive out of the base")]
    [SerializeField] float exitTime = 1f;
    [Tooltip("Speed of the vehicle driving to the door on its own at the end of a level, as a share of its top speed")]
    [SerializeField, Range(0.1f, 1f)] float driveSpeedShare = 0.7f;

    public bool IsPlacing { get; private set; }
    public bool IsDeparting { get; private set; }   // the end-of-level take-off; never reset, the level is over

    readonly System.Collections.Generic.List<Vector3> route = new System.Collections.Generic.List<Vector3>();   // reused for the drive back

    // True once the base has landed, so it can take off again.
    public bool CanDepart => playerBase != null && !IsPlacing && doorDir != Vector3.zero;

    // Defaults when the base has no BaseStats asset.
    const float DefaultWallGap = 1.5f;
    const float DefaultSpawnDistance = 10f;
    const float EntranceDistance = 7f;           // from where enemies step out of a cave or a nest
    const float VehicleInsideDistance = 0.4f;  // how far from the base centre the vehicle waits, towards the door
    const float CavityFloor = 0.35f;           // the base's cavity floor is this far above the ground
    const float RampLength = 1.6f;             // the open door reaches this far out, so the vehicle waits past it
    const float RampWidth = 2.4f;              // the 2 m door and a little more
    const float CoverMargin = 0.6f;            // ground cover is cleared this much wider than the footprint
    const float DustHeight = 5f;               // below this height the engines blow dust off the ground
    const float FloorClearance = 0.1f;     // the ground collider's top is at y = 0; start the check just above it
    static readonly Color Valid = new Color(0.3f, 1f, 0.4f, 0.4f);
    static readonly Color Invalid = new Color(1f, 0.3f, 0.25f, 0.4f);

    PlayerBase playerBase;
    GameObject vehicle;
    CameraFollow cameraFollow;
    Camera cam;
    MapBuilder map;
    float wallGap, minSpawnDistance;
    float vehicleRadius;                   // half the vehicle's widest side, so it comes out clear of the base
    Vector3 doorDir;                       // the way the door faces, set when the base lands

    Bounds footprint;                      // the base's world bounds before it was hidden
    Vector3 centerOffset;                  // base transform position -> footprint centre (XZ)
    readonly Collider[] hits = new Collider[64];

    Vector3 spot;                          // chosen footprint centre (XZ), y is the footprint's own
    bool hasSpot, spotValid;

    GameObject uiRoot, ghost;
    Material ghostMat;
    TextMeshProUGUI statusText;
    Button deployButton;

    void Awake() { Instance = this; }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (ghostMat != null) Destroy(ghostMat);
    }

    // Start, not Awake: every Awake must have run so PlayerBase.Instance is set.
    void Start()
    {
        playerBase = PlayerBase.Instance;
        if (playerBase == null) return;

        var v = FindFirstObjectByType<VehicleController>();
        vehicle = v != null ? v.gameObject : null;
        cam = Camera.main;
        cameraFollow = FindFirstObjectByType<CameraFollow>();
        map = FindFirstObjectByType<MapBuilder>();

        BaseStats s = playerBase.stats;
        wallGap = s != null ? s.placementWallGap : DefaultWallGap;
        minSpawnDistance = s != null ? s.minSpawnDistance : DefaultSpawnDistance;

        // Measure BEFORE hiding: inactive colliders have no bounds.
        footprint = MeasureBase();
        centerOffset = footprint.center - playerBase.transform.position;
        centerOffset.y = 0f;

        if (vehicle != null)
        {
            Collider vc = vehicle.GetComponentInChildren<Collider>();
            if (vc != null) vehicleRadius = Mathf.Max(vc.bounds.extents.x, vc.bounds.extents.z);
        }

        playerBase.gameObject.SetActive(false);
        if (vehicle != null) vehicle.SetActive(false);
        RebuildNav(footprint);              // the pathfinding grid forgets the hidden base

        if (cameraFollow != null) cameraFollow.SetOverview(true);
        BuildUI();
        IsPlacing = true;
    }

    // ---- Tap and validation ------------------------------------------------------

    void OnTap(Vector2 screenPos)
    {
        if (!IsPlacing || cam == null) return;

        Ray ray = cam.ScreenPointToRay(screenPos);
        if (!new Plane(Vector3.up, 0f).Raycast(ray, out float enter)) return;
        Vector3 p = ray.GetPoint(enter);

        // Only re-validate here, when the ghost moves, never per frame.
        spot = new Vector3(p.x, footprint.center.y, p.z);
        hasSpot = true;
        string reason = Validate(spot);
        spotValid = reason == null;

        ghost.transform.position = spot;
        ghost.SetActive(true);
        if (ghostMat != null) ghostMat.color = spotValid ? Valid : Invalid;

        statusText.text = spotValid ? "" : reason;
        deployButton.interactable = spotValid;
    }

    // Returns null when the base may land here, otherwise a short reason.
    string Validate(Vector3 center)
    {
        Vector3 half = footprint.extents;

        // 1. The whole footprint inside the map.
        if (map != null)
        {
            // Corners, edge middles and centre: the outline has no bays narrow enough to slip between them.
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                    if (!map.Contains(center + new Vector3(x * half.x, 0f, z * half.z))) return "Outside the map";
        }

        // 2. Far enough from every enemy spawn.
        float minSqr = minSpawnDistance * minSpawnDistance;
        foreach (EnemySpawner sp in EnemySpawner.All)
        {
            if (sp.spawnPoints != null && sp.spawnPoints.Length > 0)
            {
                foreach (Transform t in sp.spawnPoints)
                    if (t != null && TooClose(center, t.position, minSqr)) return "Too close to the enemy spawn";
            }
            else if (TooClose(center, sp.transform.position, minSqr)) return "Too close to the enemy spawn";
        }

        // Nor in front of a cave or a nest: enemies step out there.
        float exitSqr = EntranceDistance * EntranceDistance;
        foreach (Entrance e in Entrance.All)
            if (TooClose(center, e.Exit, exitSqr)) return "Too close to the enemy spawn";

        // 3. No wall in the footprint grown by the gap, so the vehicle and enemies can pass around the base.
        float bottom = FloorClearance;
        float top = Mathf.Max(footprint.max.y, bottom + 0.1f);
        Vector3 boxCenter = new Vector3(center.x, (bottom + top) * 0.5f, center.z);
        Vector3 boxHalf = new Vector3(half.x + wallGap, (top - bottom) * 0.5f, half.z + wallGap);

        // shortcut: the footprint is the base's world AABB and the box is not rotated, so a base turned 45 degrees is over-cautious.
        int n = Physics.OverlapBoxNonAlloc(boxCenter, boxHalf, hits, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider col = hits[i];
            if (col.attachedRigidbody != null) continue;      // moving things are not walls
            return "Too close to a wall";
        }

        // 4. Room in front of at least one side for the door ramp and the vehicle.
        if (DoorSide(center) == Vector3.zero) return "No room for the door";
        return null;
    }

    // The side the door faces: towards the map centre if there is room for the ramp and the vehicle there,
    // else the next best of the four sides. Vector3.zero = no side has room.
    Vector3 DoorSide(Vector3 center)
    {
        Vector3 mapCenter = map != null ? map.transform.position : Vector3.zero;
        Vector3 d = mapCenter - center;
        Vector3 x = new Vector3(d.x >= 0f ? 1f : -1f, 0f, 0f);
        Vector3 z = new Vector3(0f, 0f, d.z >= 0f ? 1f : -1f);
        bool xFirst = Mathf.Abs(d.x) > Mathf.Abs(d.z);
        Vector3 a = xFirst ? x : z, b = xFirst ? z : x;
        if (DoorClear(center, a)) return a;
        if (DoorClear(center, b)) return b;
        if (DoorClear(center, -b)) return -b;
        if (DoorClear(center, -a)) return -a;
        return Vector3.zero;
    }

    // No wall in the strip in front of that side: the ramp, then the vehicle, with a little room on both sides.
    bool DoorClear(Vector3 center, Vector3 dir)
    {
        Vector3 half = footprint.extents;
        float edge = Mathf.Abs(dir.x) > 0.5f ? half.x : half.z;
        float length = RampLength + 2f * vehicleRadius + wallGap * 0.5f;
        float across = Mathf.Max(1.3f, vehicleRadius + 0.4f);   // the door is 2 m wide
        float bottom = FloorClearance, top = 1.5f;
        Vector3 boxCenter = center + dir * (edge + length * 0.5f);
        boxCenter.y = (bottom + top) * 0.5f;
        Vector3 boxHalf = Mathf.Abs(dir.x) > 0.5f
            ? new Vector3(length * 0.5f, (top - bottom) * 0.5f, across)
            : new Vector3(across, (top - bottom) * 0.5f, length * 0.5f);

        int n = Physics.OverlapBoxNonAlloc(boxCenter, boxHalf, hits, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (hits[i].attachedRigidbody == null) return false;   // moving things are not walls
        return true;
    }

    static bool TooClose(Vector3 a, Vector3 b, float minSqr)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return dx * dx + dz * dz < minSqr;
    }

    // ---- Deploy ------------------------------------------------------------------

    void Deploy()
    {
        if (!IsPlacing || !hasSpot || !spotValid) return;
        hasSpot = false;                    // a second tap on DEPLOY or the map must not start another landing
        StartCoroutine(Land());
    }

    // The base drops in, deploys its legs, shakes the ground, opens the door and lets the vehicle drive out.
    // IsPlacing stays true until the door has closed again, so no wave starts earlier.
    IEnumerator Land()
    {
        // Face the door (the model's -Z) at the free side nearest the map centre, in 90 degree steps so the square footprint stays valid.
        Vector3 dir = DoorSide(spot);
        if (dir == Vector3.zero) dir = Vector3.back;   // Validate refused such spots; only a safety net
        doorDir = dir;

        // centerOffset was measured with the old rotation; turn it with the base.
        Transform bt = playerBase.transform;
        Quaternion rot = Quaternion.LookRotation(-dir);
        centerOffset = rot * Quaternion.Inverse(bt.rotation) * centerOffset;
        Vector3 landed = new Vector3(spot.x - centerOffset.x, bt.position.y, spot.z - centerOffset.z);
        Vector3 airborne = landed + Vector3.up * dropHeight;
        bt.SetPositionAndRotation(airborne, rot);

        // Bounds from the known footprint, not re-read: collider bounds can be stale right after a move.
        RebuildNav(new Bounds(spot, footprint.size));

        // No grass or stones poking through the base floor or the door ramp.
        GroundCover cover = map != null ? map.GetComponent<GroundCover>() : null;
        if (cover != null)
        {
            cover.Clear(new Bounds(spot, footprint.size + Vector3.one * CoverMargin));
            float edge = Mathf.Abs(dir.x) > 0.5f ? footprint.extents.x : footprint.extents.z;
            Vector3 ramp = Mathf.Abs(dir.x) > 0.5f ? new Vector3(RampLength, 1f, RampWidth) : new Vector3(RampWidth, 1f, RampLength);
            cover.Clear(new Bounds(spot + dir * (edge + RampLength * 0.5f), ramp));
        }

        Destroy(uiRoot);
        Destroy(ghost);
        Cinematic.Show(true);

        LanderBaseVisual visual = Visual();
        visual.SetLegs(0f);
        visual.SetDoor(0f);

        // The vehicle waits (inactive) inside the base, so the camera already looks at the landing spot.
        Transform vt = null;
        Rigidbody rb = null;
        VehicleController vc = null;
        float vehicleY = 0f;
        Vector3 inside = default, outside = default;
        if (vehicle != null)
        {
            vt = vehicle.transform;
            rb = vehicle.GetComponent<Rigidbody>();
            vc = vehicle.GetComponent<VehicleController>();
            vehicleY = vt.position.y;
            inside = new Vector3(landed.x + dir.x * VehicleInsideDistance, vehicleY + CavityFloor, landed.z + dir.z * VehicleInsideDistance);
            outside = OutsidePoint(dir, vehicleY);
            vt.SetPositionAndRotation(inside, Quaternion.LookRotation(dir));
        }
        playerBase.gameObject.SetActive(true);
        if (cameraFollow != null) cameraFollow.SetOverview(false);

        // Descent with ease-out; the legs open during the last legTime seconds.
        Vector3 ground = new Vector3(landed.x, 0.05f, landed.z);
        if (SoundBank.Instance != null) Audio.Play(SoundBank.Instance.baseEngine, ground);
        visual.SetThrusters(true);
        for (float t = 0f; t < dropTime; t += Time.deltaTime)
        {
            float k = 1f - Mathf.Clamp01(t / dropTime);
            float height = dropHeight * k * k * k;
            bt.position = landed + Vector3.up * height;
            visual.SetLegs(Mathf.Clamp01((t - (dropTime - legTime)) / legTime));
            visual.Dust(1f - height / DustHeight);
            yield return null;
        }
        bt.position = landed;
        visual.SetLegs(1f);

        // Touchdown.
        visual.SetThrusters(false);
        visual.DustBurst();
        if (SoundBank.Instance != null) Audio.Play(SoundBank.Instance.bossSlam, ground, 0.6f);
        Haptics.Pulse(60);
        if (cameraFollow != null) cameraFollow.Shake(0.35f, 0.35f);

        yield return Wait(0.2f);
        yield return MoveDoor(visual, true);

        if (vehicle != null)
        {
            // Carry the vehicle out by hand: no physics and no player input until it is on the ground.
            bool wasKinematic = rb != null && rb.isKinematic;
            if (rb != null) rb.isKinematic = true;
            if (vc != null) vc.enabled = false;
            vehicle.SetActive(true);

            for (float t = 0f; t < exitTime; t += Time.deltaTime)
            {
                vt.position = Vector3.Lerp(inside, outside, Mathf.SmoothStep(0f, 1f, t / exitTime));
                yield return null;
            }
            vt.position = outside;

            if (rb != null)
            {
                rb.isKinematic = wasKinematic;
                if (!wasKinematic) rb.linearVelocity = Vector3.zero;
            }
            if (vc != null) vc.enabled = true;
        }

        yield return MoveDoor(visual, false);

        Cinematic.Show(false);
        IsPlacing = false;
    }

    // The base takes off again at the end of a level. The vehicle drives into it by itself, the door closes and the
    // base flies away. After a retreat the vehicle may be far away: it drives the whole way back.
    // The letterbox stays on: the caller hides it just before the end screen.
    public IEnumerator Depart()
    {
        IsDeparting = true;
        Cinematic.Show(true);
        Transform bt = playerBase.transform;
        Vector3 landed = bt.position;
        LanderBaseVisual visual = Visual();
        Vector3 dir = doorDir;

        if (vehicle != null)
        {
            Transform vt = vehicle.transform;
            Rigidbody rb = vehicle.GetComponent<Rigidbody>();
            var vc = vehicle.GetComponent<VehicleController>();
            if (vc != null) vc.enabled = false;
            if (rb != null)                // the level ends, so none of this is set back
            {
                rb.linearVelocity = Vector3.zero;
                rb.isKinematic = true;
                rb.interpolation = RigidbodyInterpolation.None;   // else interpolation keeps pulling the transform back to the old body pose
            }

            float y = vt.position.y;
            Vector3 outside = OutsidePoint(dir, y);
            Quaternion toBase = Quaternion.LookRotation(-dir);

            // Drive back along an A* route around walls and the base (the same NavGrid the enemies use);
            // without a grid, or with no route, it drives straight.
            NavGrid nav = FindFirstObjectByType<NavGrid>();
            if (nav == null || !nav.FindPath(vt.position, outside, 0.3f, false, route)) route.Clear();
            route.Add(outside);
            // The vehicle stays exactly on the route (cutting a corner could take it through a wall). Only the speed
            // (up from rest, down into the stop) and the turning are smoothed.
            float driveSpeed = vc != null && vc.MaxSpeed > 0f ? vc.MaxSpeed * driveSpeedShare : 4f;
            float remaining = 0f;
            Vector3 prev = vt.position;
            for (int i = 0; i < route.Count; i++)
            {
                route[i] = new Vector3(route[i].x, y, route[i].z);
                remaining += Vector3.Distance(prev, route[i]);
                prev = route[i];
            }
            float speed = 0f;
            Vector3 pos = new Vector3(vt.position.x, y, vt.position.z);   // tracked here, never read back from the transform
            for (int i = 0; i < route.Count; i++)
            {
                while (true)
                {
                    float dt = Time.deltaTime;
                    Vector3 to = route[i] - pos;
                    float dist = to.magnitude;
                    if (dist < 0.01f) break;
                    speed = Mathf.MoveTowards(speed, Mathf.Min(driveSpeed, remaining * 2.5f + 0.5f), driveSpeed * 2f * dt);
                    float step = Mathf.Min(dist, speed * dt);
                    pos += to / dist * step;
                    vt.position = pos;
                    remaining -= step;
                    vt.rotation = Quaternion.Slerp(vt.rotation, Quaternion.LookRotation(to), Mathf.Min(1f, 10f * dt));
                    yield return null;
                }
            }
            vt.position = outside;

            Quaternion from = vt.rotation;
            for (float t = 0f; t < 0.4f; t += Time.deltaTime)
            {
                vt.rotation = Quaternion.Slerp(from, toBase, t / 0.4f);
                yield return null;
            }
            vt.rotation = toBase;

            yield return MoveDoor(visual, true);

            Vector3 inside = new Vector3(landed.x + dir.x * VehicleInsideDistance, y + CavityFloor, landed.z + dir.z * VehicleInsideDistance);
            for (float t = 0f; t < exitTime; t += Time.deltaTime)
            {
                vt.position = Vector3.Lerp(outside, inside, Mathf.SmoothStep(0f, 1f, t / exitTime));
                yield return null;
            }
            vehicle.SetActive(false);

            yield return MoveDoor(visual, false);
        }

        // Take-off: legs fold, the base rises with ease-in.
        if (SoundBank.Instance != null) Audio.Play(SoundBank.Instance.baseEngine, landed);
        visual.SetThrusters(true);
        if (cameraFollow != null) cameraFollow.Shake(0.2f, 0.4f);
        for (float t = 0f; t < dropTime; t += Time.deltaTime)
        {
            float k = Mathf.Clamp01(t / dropTime);
            float height = dropHeight * k * k * k;
            bt.position = landed + Vector3.up * height;
            visual.SetLegs(1f - Mathf.Clamp01(t / legTime));
            visual.Dust(1f - height / DustHeight);
            yield return null;
        }
        bt.position = landed + Vector3.up * dropHeight;
        visual.SetLegs(0f);
        visual.Dust(0f);
        visual.SetThrusters(false);
    }

    LanderBaseVisual Visual()
    {
        var visual = playerBase.GetComponentInChildren<LanderBaseVisual>(true);
        return visual != null ? visual : playerBase.gameObject.AddComponent<LanderBaseVisual>();
    }

    // Opens or closes the door over doorTime, with its sound.
    IEnumerator MoveDoor(LanderBaseVisual visual, bool open)
    {
        if (SoundBank.Instance != null) Audio.Play(SoundBank.Instance.baseDoor, playerBase.transform.position, 1f, 0f);
        for (float t = 0f; t < doorTime; t += Time.deltaTime)
        {
            float k = t / doorTime;
            visual.SetDoor(open ? k : 1f - k);
            yield return null;
        }
        visual.SetDoor(open ? 1f : 0f);
    }

    static IEnumerator Wait(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
    }

    // Where the vehicle stands outside the base: past the footprint edge along dir, plus its own size and half the wall gap.
    Vector3 OutsidePoint(Vector3 dir, float y)
    {
        Vector3 half = footprint.extents;
        float tx = Mathf.Abs(dir.x) > 0.0001f ? half.x / Mathf.Abs(dir.x) : float.MaxValue;
        float tz = Mathf.Abs(dir.z) > 0.0001f ? half.z / Mathf.Abs(dir.z) : float.MaxValue;
        float dist = Mathf.Min(tx, tz) + RampLength + vehicleRadius + wallGap * 0.5f;
        Vector3 pos = spot + dir * dist;
        return new Vector3(pos.x, y, pos.z);
    }

    void RebuildNav(Bounds b)
    {
        // Find, not NavGrid.Instance: that getter would create a grid, and we only want to update an existing one.
        NavGrid nav = FindFirstObjectByType<NavGrid>();
        if (nav == null) return;
        b.Expand(2f * (nav.agentRadius + nav.cellSize));     // cells next to the base are blocked too (obstacles are grown)
        nav.RebuildArea(b);
    }

    // The combined bounds of the base's solid colliders; renderers if it has none.
    Bounds MeasureBase()
    {
        bool found = false;
        var b = new Bounds(playerBase.transform.position, Vector3.zero);

        foreach (Collider c in playerBase.GetComponentsInChildren<Collider>())
        {
            if (c.isTrigger) continue;
            if (!found) { b = c.bounds; found = true; }
            else b.Encapsulate(c.bounds);
        }
        if (found) return b;

        // shortcut: the renderer fallback also counts anything visual (such as a repair zone circle), so give the base a collider.
        foreach (Renderer r in playerBase.GetComponentsInChildren<Renderer>())
        {
            if (!found) { b = r.bounds; found = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    // ---- UI (built in code, nothing to set up) -------------------------------------

    void BuildUI()
    {
        // The ghost box: no collider, no shadows, one material instance made once.
        ghost = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ghost.name = "BaseGhost";
        Destroy(ghost.GetComponent<Collider>());
        ghost.transform.localScale = footprint.size;
        var mr = ghost.GetComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        if (ghostMaterial != null)
        {
            ghostMat = new Material(ghostMaterial);
            mr.sharedMaterial = ghostMat;
        }
        else
        {
            Debug.LogWarning("BasePlacement has no Ghost Material, so no ghost box is drawn.", this);
            mr.enabled = false;
        }
        ghost.SetActive(false);

        uiRoot = new GameObject("PlacementUI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        uiRoot.transform.SetParent(transform, false);
        var canvas = uiRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;                    // above the sticks, so they can't be used while placing

        var scaler = uiRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // Full-screen invisible layer that catches the taps. Created first so the button is drawn above it.
        var catcher = new GameObject("TapCatcher", typeof(RectTransform), typeof(Image), typeof(TapCatcher));
        catcher.transform.SetParent(uiRoot.transform, false);
        var catcherRt = (RectTransform)catcher.transform;
        catcherRt.anchorMin = Vector2.zero;
        catcherRt.anchorMax = Vector2.one;
        catcherRt.offsetMin = catcherRt.offsetMax = Vector2.zero;
        catcher.GetComponent<Image>().color = Color.clear;
        catcher.GetComponent<TapCatcher>().owner = this;

        TextMeshProUGUI hint = UIKit.NewText(uiRoot.transform, "Tap where your base should land", 56, TextAnchor.MiddleCenter, UIKit.TextRole.Label, false);
        var hintRt = hint.rectTransform;
        hintRt.anchorMin = hintRt.anchorMax = hintRt.pivot = new Vector2(0.5f, 1f);
        hintRt.anchoredPosition = new Vector2(0f, -28f);
        hintRt.sizeDelta = new Vector2(1400f, 80f);

        statusText = UIKit.NewText(uiRoot.transform, "", 44, TextAnchor.MiddleCenter, UIKit.TextRole.Label, false);
        statusText.color = UIKit.Red;
        var statusRt = statusText.rectTransform;
        statusRt.anchorMin = statusRt.anchorMax = statusRt.pivot = new Vector2(0.5f, 1f);
        statusRt.anchoredPosition = new Vector2(0f, -110f);
        statusRt.sizeDelta = new Vector2(1400f, 70f);

        deployButton = UIKit.NewButton(uiRoot.transform, "DEPLOY", UIKit.Green, 420f, 120f, 56);
        var btnRt = (RectTransform)deployButton.transform;
        btnRt.anchorMin = btnRt.anchorMax = btnRt.pivot = new Vector2(0.5f, 0f);
        btnRt.anchoredPosition = new Vector2(0f, 50f);
        btnRt.sizeDelta = new Vector2(420f, 120f);
        deployButton.interactable = false;           // until a valid spot is picked
        deployButton.onClick.AddListener(Deploy);
    }

    // Passes taps on the full-screen image to the placement.
    class TapCatcher : MonoBehaviour, IPointerDownHandler
    {
        public BasePlacement owner;
        public void OnPointerDown(PointerEventData e) { owner.OnTap(e.position); }
    }
}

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
    [SerializeField] float doorTime = 0.5f;
    [Tooltip("Seconds the vehicle takes to drive out of the base")]
    [SerializeField] float exitTime = 1f;
    [Tooltip("Radius of the dust ring at touchdown, in metres")]
    [SerializeField] float ringRadius = 3.5f;

    public bool IsPlacing { get; private set; }

    // Defaults when the base has no BaseStats asset.
    const float DefaultWallGap = 1.5f;
    const float DefaultSpawnDistance = 10f;
    const float VehicleInsideDistance = 0.4f;  // how far from the base centre the vehicle waits, towards the door
    const float CavityFloor = 0.35f;           // the base's cavity floor is this far above the ground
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
            Vector3 c = map.transform.position;
            if (Mathf.Abs(center.x - c.x) + half.x > map.Size.x * 0.5f ||
                Mathf.Abs(center.z - c.z) + half.z > map.Size.y * 0.5f)
                return "Outside the map";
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
        return null;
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
        // Face the door (the model's -Z) at the map centre, in 90 degree steps so the square footprint stays valid.
        Vector3 mapCenter = map != null ? map.transform.position : Vector3.zero;
        Vector3 dir = mapCenter - spot;
        dir.y = 0f;
        dir = Mathf.Abs(dir.x) > Mathf.Abs(dir.z) ? new Vector3(Mathf.Sign(dir.x), 0f, 0f)
                                                  : new Vector3(0f, 0f, dir.z != 0f ? Mathf.Sign(dir.z) : -1f);

        // centerOffset was measured with the old rotation; turn it with the base.
        Transform bt = playerBase.transform;
        Quaternion rot = Quaternion.LookRotation(-dir);
        centerOffset = rot * Quaternion.Inverse(bt.rotation) * centerOffset;
        Vector3 landed = new Vector3(spot.x - centerOffset.x, bt.position.y, spot.z - centerOffset.z);
        Vector3 airborne = landed + Vector3.up * dropHeight;
        bt.SetPositionAndRotation(airborne, rot);

        // Bounds from the known footprint, not re-read: collider bounds can be stale right after a move.
        RebuildNav(new Bounds(spot, footprint.size));

        Destroy(uiRoot);
        Destroy(ghost);

        var visual = playerBase.GetComponentInChildren<LanderBaseVisual>(true);
        if (visual == null) visual = playerBase.gameObject.AddComponent<LanderBaseVisual>();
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
        for (float t = 0f; t < dropTime; t += Time.deltaTime)
        {
            float k = 1f - Mathf.Clamp01(t / dropTime);
            bt.position = landed + Vector3.up * (dropHeight * k * k * k);
            visual.SetLegs(Mathf.Clamp01((t - (dropTime - legTime)) / legTime));
            yield return null;
        }
        bt.position = landed;
        visual.SetLegs(1f);

        // Touchdown.
        Vector3 ground = new Vector3(landed.x, 0.05f, landed.z);     // just above the floor so the ring is not z-fighting
        PlanetDef planet = MapBuilder.CurrentPlanet();
        Vfx.Play(Vfx.Kind.BossSlamRing, ground, planet != null ? planet.groundColor : new Color(0.62f, 0.52f, 0.38f), ringRadius);
        if (SoundBank.Instance != null) Audio.Play(SoundBank.Instance.bossSlam, ground, 0.6f);
        Haptics.Pulse(60);
        if (cameraFollow != null) cameraFollow.Shake(0.35f, 0.35f);

        yield return Wait(0.2f);
        for (float t = 0f; t < doorTime; t += Time.deltaTime) { visual.SetDoor(t / doorTime); yield return null; }
        visual.SetDoor(1f);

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

        for (float t = 0f; t < doorTime; t += Time.deltaTime) { visual.SetDoor(1f - t / doorTime); yield return null; }
        visual.SetDoor(0f);

        IsPlacing = false;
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
        float dist = Mathf.Min(tx, tz) + vehicleRadius + wallGap * 0.5f;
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

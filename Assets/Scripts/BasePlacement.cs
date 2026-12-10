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

    public bool IsPlacing { get; private set; }

    // Defaults when the base has no BaseStats asset.
    const float DefaultWallGap = 1.5f;
    const float DefaultSpawnDistance = 10f;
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
    Text statusText;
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

        // Move the base so its footprint centre is on the chosen spot (keep its own Y and rotation).
        Transform bt = playerBase.transform;
        bt.position = new Vector3(spot.x - centerOffset.x, bt.position.y, spot.z - centerOffset.z);
        playerBase.gameObject.SetActive(true);

        // Bounds from the known footprint, not re-read: collider bounds can be stale right after a move.
        var placed = new Bounds(spot, footprint.size);
        RebuildNav(placed);

        if (vehicle != null) PlaceVehicle();

        if (cameraFollow != null) cameraFollow.SetOverview(false);

        Destroy(uiRoot);
        Destroy(ghost);
        IsPlacing = false;
    }

    // Puts the vehicle just outside the base, on the side that faces the map centre, looking away from the base.
    void PlaceVehicle()
    {
        Vector3 mapCenter = map != null ? map.transform.position : Vector3.zero;
        Vector3 dir = mapCenter - spot;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.back;
        dir.Normalize();

        // Distance from the centre to the footprint edge along dir, plus the vehicle's own size and half the wall gap.
        Vector3 half = footprint.extents;
        float tx = Mathf.Abs(dir.x) > 0.0001f ? half.x / Mathf.Abs(dir.x) : float.MaxValue;
        float tz = Mathf.Abs(dir.z) > 0.0001f ? half.z / Mathf.Abs(dir.z) : float.MaxValue;
        float dist = Mathf.Min(tx, tz) + vehicleRadius + wallGap * 0.5f;

        Transform vt = vehicle.transform;
        Vector3 pos = spot + dir * dist;
        vt.SetPositionAndRotation(new Vector3(pos.x, vt.position.y, pos.z), Quaternion.LookRotation(dir));
        vehicle.SetActive(true);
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

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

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

        Text hint = NewText("Hint", font, "Tap where your base should land", 56, new Color(1f, 1f, 1f));
        var hintRt = hint.rectTransform;
        hintRt.anchorMin = hintRt.anchorMax = hintRt.pivot = new Vector2(0.5f, 1f);
        hintRt.anchoredPosition = new Vector2(0f, -28f);
        hintRt.sizeDelta = new Vector2(1400f, 80f);

        statusText = NewText("Status", font, "", 44, new Color(1f, 0.45f, 0.4f));
        var statusRt = statusText.rectTransform;
        statusRt.anchorMin = statusRt.anchorMax = statusRt.pivot = new Vector2(0.5f, 1f);
        statusRt.anchoredPosition = new Vector2(0f, -110f);
        statusRt.sizeDelta = new Vector2(1400f, 70f);

        var btnGo = new GameObject("DeployButton", typeof(RectTransform), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(uiRoot.transform, false);
        var btnRt = (RectTransform)btnGo.transform;
        btnRt.anchorMin = btnRt.anchorMax = btnRt.pivot = new Vector2(0.5f, 0f);
        btnRt.anchoredPosition = new Vector2(0f, 50f);
        btnRt.sizeDelta = new Vector2(420f, 120f);
        var btnImage = btnGo.GetComponent<Image>();
        btnImage.color = new Color(0.2f, 0.65f, 0.35f);
        deployButton = btnGo.GetComponent<Button>();
        deployButton.targetGraphic = btnImage;
        deployButton.interactable = false;           // until a valid spot is picked
        deployButton.onClick.AddListener(Deploy);

        Text label = NewText("Label", font, "DEPLOY", 56, Color.white);
        label.transform.SetParent(btnGo.transform, false);
        var labelRt = label.rectTransform;
        labelRt.anchorMin = Vector2.zero;
        labelRt.anchorMax = Vector2.one;
        labelRt.offsetMin = labelRt.offsetMax = Vector2.zero;
    }

    Text NewText(string name, Font font, string content, int size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(uiRoot.transform, false);

        var t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.color = color;
        t.text = content;
        t.raycastTarget = false;
        return t;
    }

    // Passes taps on the full-screen image to the placement.
    class TapCatcher : MonoBehaviour, IPointerDownHandler
    {
        public BasePlacement owner;
        public void OnPointerDown(PointerEventData e) { owner.OnTap(e.position); }
    }
}

using UnityEngine;

/// <summary>
/// Sits on the vehicle. Spawns the hull model, swaps it when the hull or its level milestone
/// changes, and moves the real turret onto the new hull's turret mount (keeping its aim and size).
/// The model is always spawned under the object that carries the vehicle's Rigidbody, so it moves with the vehicle.
/// </summary>
public class HullVisualSlot : MonoBehaviour
{
    [Tooltip("Found automatically (the object with the vehicle's Rigidbody). Only used if none is found")]
    [SerializeField] Transform vehicleRoot;
    [Tooltip("Empty child where the hull model is spawned. Created automatically if left empty")]
    [SerializeField] Transform visualParent;
    [SerializeField] Transform turret;          // the real turret object; survives hull swaps

    [Header("Size")]
    [Min(0.01f), Tooltip("Multiplies the hull model's size when it is spawned. 0.5 = half size")]
    [SerializeField] float hullScale = 0.5f;

    [Header("Height")]
    [Tooltip("World height of the ground. The bottom of the hull model is placed here, whatever height the vehicle object sits at")]
    [SerializeField] float groundWorldY = 0f;
    [Tooltip("Extra up/down shift of the hull model in metres. Negative = lower")]
    [SerializeField] float heightOffset = 0f;
    [Tooltip("Shift of the turret on its mount (x right, y up, z forward). Use a negative y to sit it lower")]
    [SerializeField] Vector3 turretOffset = Vector3.zero;

    [Header("Collider")]
    [Tooltip("Resizes the vehicle's Box Collider to match each hull model, so a big tank and a small flyer collide at their real size")]
    [SerializeField] bool fitColliderToHull = true;
    [SerializeField, Range(0.5f, 1.2f), Tooltip("1 = exactly the size of the model. A bit lower stops it snagging on walls")]
    float colliderFit = 1f;
    [Tooltip("The collider's bottom stays this far above the ground, so it doesn't rub on the floor")]
    [SerializeField] float colliderGroundClearance = 0.05f;
    [Tooltip("Also sets the vehicle's Health radius to the hull's size. Enemies (like a detonator) and turrets use that radius to judge how close the vehicle is")]
    [SerializeField] bool matchHealthRadius = true;

    [Header("Fallback look (only used if there is no VehicleController)")]
    [SerializeField] HullStats equipOnStart;    // optional: spawn this hull's model when the scene starts
    [SerializeField, Min(1)] int startLevel = 1;

    public HullVisual Current { get; private set; }
    public event System.Action<HullVisual> VisualChanged;

    GameObject currentPrefab;
    VehicleController vehicle;
    bool warnedNoPrefab;
    float driveY;   // the height the vehicle drives at; it may be lifted (inside the base) when the model is spawned

    void Awake()
    {
        // The vehicle is whatever object carries the Rigidbody (the same rule TurretWeapon uses).
        // Look on this object, above it, below it, and above the turret.
        Rigidbody rb = GetComponentInParent<Rigidbody>();
        if (rb == null) rb = GetComponentInChildren<Rigidbody>();
        if (rb == null && turret != null) rb = turret.GetComponentInParent<Rigidbody>();

        if (rb != null) vehicleRoot = rb.transform;
        else if (vehicleRoot == null) vehicleRoot = transform;

        Debug.Log($"HullVisualSlot: the hull model will follow '{vehicleRoot.name}' " +
                  (rb != null ? "(its Rigidbody was found)." : "(NO Rigidbody found - it may not move with the vehicle)."), this);

        vehicle = vehicleRoot.GetComponent<VehicleController>();
        driveY = vehicleRoot.position.y;

        if (visualParent == null)
        {
            visualParent = new GameObject("HullVisual").transform;
            visualParent.SetParent(vehicleRoot, false);
        }
        else if (!visualParent.IsChildOf(vehicleRoot))
        {
            Debug.LogWarning("HullVisualSlot: Visual Parent was not under the moving vehicle, so it was moved there.", this);
            visualParent.SetParent(vehicleRoot, false);
            visualParent.localPosition = Vector3.zero;
            visualParent.localRotation = Quaternion.identity;
            visualParent.localScale = Vector3.one;
        }
    }

    // Put the model's feet on the ground. The vehicle object itself may sit higher (e.g. y = 0.4 so its collider clears the floor).
    void AlignToGround()
    {
        float offset = groundWorldY - driveY + heightOffset;
        float sy = Mathf.Max(0.0001f, vehicleRoot.lossyScale.y);
        visualParent.localPosition = new Vector3(0f, offset / sy, 0f);
        Debug.Log($"HullVisualSlot: hull model shifted {offset:0.00} m to sit at ground height {groundWorldY:0.00}.", this);
    }

    void Start()
    {
        AlignToGround();
        if (vehicle != null) return;   // Update follows the vehicle's hull and level from now on

        if (equipOnStart != null) Equip(equipOnStart, startLevel);
        else Debug.LogWarning("HullVisualSlot: no VehicleController found and 'Equip On Start' is empty, so no hull model is spawned.", this);
    }

    // Checked every frame (it is cheap): when the vehicle's hull asset or level changes and the look for it is
    // a different model, the model is swapped by itself. This is what makes the milestone designs appear.
    void Update()
    {
        if (vehicle == null || vehicle.stats == null) return;

        GameObject prefab = vehicle.stats.GetVisualPrefab(vehicle.level);
        if (prefab == null)
        {
            if (!warnedNoPrefab)
            {
                warnedNoPrefab = true;
                Debug.LogWarning($"HullVisualSlot: '{vehicle.stats.name}' has no Visual Prefab for level {vehicle.level}, so the current model stays. Add an entry to its Visual Stages (From Level 1).", vehicle.stats);
            }
            return;
        }
        warnedNoPrefab = false;
        if (prefab != currentPrefab) Equip(prefab);
    }

    /// <summary>Call this when the player equips a hull or the hull level changes.</summary>
    public void Equip(HullStats hull, int level)
    {
        GameObject prefab = hull.GetVisualPrefab(level);
        if (prefab == null)
        {
            Debug.LogWarning($"HullVisualSlot: '{hull.name}' has no Visual Prefab for level {level}. Add an entry to its Visual Stages (From Level 1) and drag the hull prefab into it.", hull);
            return;
        }
        Equip(prefab);
    }

    public void Equip(GameObject prefab)
    {
        if (prefab == null || prefab == currentPrefab) return;   // same look: nothing to do
        currentPrefab = prefab;   // set first, so a broken prefab is reported once, not spawned again every frame

        Quaternion turretRot = turret ? turret.rotation : Quaternion.identity;
        if (turret) turret.SetParent(vehicleRoot, true);         // rescue the turret before the old hull goes

        if (Current != null)
        {
            Current.OnUnequip();
            Destroy(Current.gameObject);
        }

        var go = Instantiate(prefab, visualParent);
        go.transform.localPosition = Vector3.zero;
        go.transform.localScale = prefab.transform.localScale * hullScale;

        Current = go.GetComponent<HullVisual>();
        if (Current == null)
        {
            Debug.LogError($"'{prefab.name}' has no HullVisual component on its root. If this is the model file (.fbx) from your Models folder, use the prefab made from it instead: the one with the hull visual script on its root.", prefab);
            Destroy(go);
            return;
        }
        go.transform.localRotation = Quaternion.Euler(0f, Current.ModelYaw, 0f);   // turns a backwards-facing model round
        Current.Initialize(vehicleRoot);                                           // must run after the turn: it records the rest pose
        if (fitColliderToHull) FitCollider(go);

        if (turret && Current.TurretMount)
        {
            turret.SetParent(Current.TurretMount, true);          // true = keeps the turret's world size, even if the hull model is scaled
            turret.localPosition = turretOffset;
            turret.rotation = turretRot;                          // keep current aim direction
            if (Current.PlaceholderTurret) Current.PlaceholderTurret.SetActive(false);
        }

        VisualChanged?.Invoke(Current);
    }
    // Sizes the vehicle's Box Collider to the hull model: the box around all its meshes (the placeholder turret
    // is left out), measured in the vehicle's own space so it turns with the vehicle.
    void FitCollider(GameObject model)
    {
        BoxCollider box = vehicleRoot.GetComponent<BoxCollider>();
        if (box == null)
        {
            Debug.LogWarning("HullVisualSlot: there is no Box Collider on the vehicle, so the collider was not fitted to the hull.", this);
            return;
        }

        bool found = false;
        Bounds b = new Bounds();
        Matrix4x4 toRoot = vehicleRoot.worldToLocalMatrix;
        Transform skip = Current != null && Current.PlaceholderTurret ? Current.PlaceholderTurret.transform : null;

        foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            if (skip != null && mf.transform.IsChildOf(skip)) continue;

            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 m = toRoot * mf.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 p = m.MultiplyPoint3x4(corner);
                if (!found) { b = new Bounds(p, Vector3.zero); found = true; }
                else b.Encapsulate(p);
            }
        }
        if (!found) return;

        // Keep the bottom a little above the ground.
        float groundLocalY = (groundWorldY - driveY) / Mathf.Max(0.0001f, vehicleRoot.lossyScale.y);
        float minY = Mathf.Max(b.min.y, groundLocalY + colliderGroundClearance);
        float maxY = Mathf.Max(b.max.y, minY + 0.1f);

        Vector3 size = new Vector3(b.size.x * colliderFit, (maxY - minY) * colliderFit, b.size.z * colliderFit);
        Vector3 center = new Vector3(b.center.x, (minY + maxY) * 0.5f, b.center.z);

        box.center = center;
        box.size = size;

        if (matchHealthRadius)
        {
            Health health = vehicleRoot.GetComponent<Health>();
            if (health != null) health.radius = Mathf.Max(size.x, size.z) * 0.5f;
        }
        Debug.Log($"HullVisualSlot: collider fitted to the hull, size {size.x:0.00} x {size.y:0.00} x {size.z:0.00}.", this);
    }
}

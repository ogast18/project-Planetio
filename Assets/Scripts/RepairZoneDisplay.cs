using UnityEngine;

/// <summary>
/// Draws a flat green circle on the ground around the base showing where it repairs the vehicle (its Repair Range).
/// Put it on the Base object, next to PlayerBase. It only shows while repairs are possible: during the break
/// between waves (untick Only During Break to show it all the time).
/// </summary>
[RequireComponent(typeof(PlayerBase))]
public class RepairZoneDisplay : MonoBehaviour
{
    [Tooltip("A transparent green material. Duplicate your ConeMat, rename it and make the colour green")]
    [SerializeField] Material zoneMaterial;
    [SerializeField] float groundHeight = 0.04f;
    [Tooltip("Show the zone only during the break between waves, when the base repairs")]
    [SerializeField] bool onlyDuringBreak = true;
    [SerializeField, Range(16, 128)] int segments = 64;

    [Tooltip("Colour of the zone once the area is clear and the vehicle must drive back here to finish")]
    [SerializeField] Color returnColor = new Color(0.91f, 0.71f, 0.42f, 0.35f);   // UI amber #E8B46A
    [SerializeField] float returnBlinkSpeed = 4f;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    PlayerBase playerBase;
    GameObject zone;
    MeshRenderer zoneRenderer;
    MaterialPropertyBlock block;

    void Awake()
    {
        playerBase = GetComponent<PlayerBase>();

        if (zoneMaterial == null)
        {
            Debug.LogWarning("RepairZoneDisplay has no Zone Material, so no green zone is drawn.", this);
            enabled = false;
            return;
        }
        Build();
    }

    // A flat circle of radius 1 (scaled to the repair range every frame).
    void Build()
    {
        var verts = new Vector3[segments + 1];
        var tris = new int[segments * 3];
        verts[0] = Vector3.zero;
        for (int i = 0; i < segments; i++)
        {
            float a = i / (float)segments * Mathf.PI * 2f;
            verts[i + 1] = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            tris[i * 3] = 0;
            tris[i * 3 + 1] = i + 1;
            tris[i * 3 + 2] = (i + 1) % segments + 1;
        }

        var mesh = new Mesh { name = "RepairZone" };
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateBounds();

        zone = new GameObject("RepairZone");
        zone.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = zoneRenderer = zone.AddComponent<MeshRenderer>();
        mr.sharedMaterial = zoneMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        zone.SetActive(false);
    }

    void LateUpdate()
    {
        if (zone == null) return;

        float range = playerBase.Current.repairRange;
        bool repairs = playerBase.stats != null && range > 0f && playerBase.Current.vehicleRepairPercentPerSecond > 0f;
        bool inBreak = WaveManager.Instance != null && WaveManager.Instance.IsBreak;
        bool returning = GameManager.ReturnOpen && GameManager.Instance != null && GameManager.Instance.Current == GameManager.State.Playing;
        bool show = returning || (repairs && (!onlyDuringBreak || inBreak));

        // Once the level is clear the same circle shows where to drive back to: amber and blinking.
        if (returning)
        {
            range = GameManager.Instance.ReturnRadius;
            if (block == null) block = new MaterialPropertyBlock();
            Color c = returnColor;
            c.a *= 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Sin(Time.time * returnBlinkSpeed));
            block.SetColor(BaseColorId, c);
            zoneRenderer.SetPropertyBlock(block);
        }
        else if (block != null)
        {
            zoneRenderer.SetPropertyBlock(null);   // back to the material's green
            block = null;
        }

        if (zone.activeSelf != show) zone.SetActive(show);
        if (!show) return;

        Vector3 p = transform.position;
        p.y = groundHeight;
        zone.transform.position = p;
        zone.transform.localScale = new Vector3(range, 1f, range);
    }

    void OnDestroy()
    {
        if (zone != null) Destroy(zone);
    }
}

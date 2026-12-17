using UnityEngine;

// Makes a Mud disc look like a small lake: a soft dark wet ring around its edge, and a slow drift of the mud texture
// so the surface feels like still water. Visual only: the slowing comes from MudZone.
// shortcut: the ring is built once in Start from the disc's scale, so a disc rescaled later keeps the old ring.
public class MudLake : MonoBehaviour
{
    [Tooltip("Width of the wet ring around the mud, in metres")]
    [SerializeField] float shoreWidth = 0.7f;
    [SerializeField] Color shoreColor = new Color(0.05f, 0.035f, 0.02f, 0.8f);   // linear: vertex colours are not gamma-converted
    [Tooltip("Texture drift of the shared mud material, in UV per second")]
    [SerializeField] Vector2 drift = new Vector2(0.01f, 0.006f);

    const int Segments = 48;
    const float InnerRadius = 0.45f;   // local units; the mud edge is at 0.5
    const float RingY = 0.6f;          // local units; about 0.006 m above the disc centre, under the disc top

    static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

    // Only one lake moves the shared material, or the offset would add up once per disc.
    static MudLake owner;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { owner = null; }

    Mesh ring;
    Material mat;
    float offsetX, offsetY;

    void OnEnable()
    {
        if (owner != null) return;
        var r = GetComponent<Renderer>();
        if (r == null || r.sharedMaterial == null) return;
        mat = r.sharedMaterial;
        owner = this;
    }

    void OnDisable()
    {
        if (owner != this) return;
        if (mat != null) mat.SetTextureOffset(BaseMap, Vector2.zero);   // do not leave the material asset changed
        owner = null;
        mat = null;
    }

    void Update()
    {
        if (owner != this) return;
        offsetX = Mathf.Repeat(offsetX + drift.x * Time.deltaTime, 1f);
        offsetY = Mathf.Repeat(offsetY + drift.y * Time.deltaTime, 1f);
        mat.SetTextureOffset(BaseMap, new Vector2(offsetX, offsetY));
    }

    void Start()
    {
        Material fx = Resources.Load<Material>("GroundFx");
        if (fx == null) return;

        Vector3 p = transform.position;
        float ox = p.x * 0.37f + 100f, oz = p.z * 0.37f + 100f;
        float width = shoreWidth / transform.lossyScale.x;   // in local units
        Color outer = shoreColor; outer.a = 0f;

        var verts = new Vector3[Segments * 2];
        var cols = new Color[Segments * 2];
        var uvs = new Vector2[Segments * 2];
        var tris = new int[Segments * 6];
        for (int i = 0; i < Segments; i++)
        {
            float a = i * Mathf.PI * 2f / Segments;
            float c = Mathf.Cos(a), s = Mathf.Sin(a);
            // Noise is sampled on a circle, so the ring closes without a seam.
            float noise = Mathf.PerlinNoise(ox + c * 1.5f, oz + s * 1.5f);
            float outerR = 0.5f + width * (1f + (noise - 0.5f) * 0.6f);
            verts[i * 2] = new Vector3(c * InnerRadius, RingY, s * InnerRadius);
            verts[i * 2 + 1] = new Vector3(c * outerR, RingY, s * outerR);
            cols[i * 2] = shoreColor;
            cols[i * 2 + 1] = outer;
            uvs[i * 2] = uvs[i * 2 + 1] = new Vector2(0.5f, 0.5f);   // GroundFx's texture is a soft dot: sample its solid centre

            int i0 = i * 2, o0 = i0 + 1, i1 = (i + 1) % Segments * 2, o1 = i1 + 1, t = i * 6;
            tris[t] = i0; tris[t + 1] = i1; tris[t + 2] = o0;
            tris[t + 3] = i1; tris[t + 4] = o1; tris[t + 5] = o0;
        }

        ring = new Mesh { name = "MudShore" };
        ring.vertices = verts;
        ring.colors = cols;
        ring.uv = uvs;
        ring.triangles = tris;
        ring.RecalculateBounds();

        var go = new GameObject("Shore");
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = ring;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = fx;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    void OnDestroy()
    {
        if (ring != null) Destroy(ring);
    }
}

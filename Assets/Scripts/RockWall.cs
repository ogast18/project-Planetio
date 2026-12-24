using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Turns a box wall into one continuous, irregular rock ridge. The wall keeps its BoxCollider (widened to match the ridge)
// for gameplay and the NavGrid; its own renderer is switched off and a child "Rocks" object shows a procedural,
// flat-shaded ridge mesh. The same wall always gets the same ridge (seeded by position).
// shortcut: the wall must be rotated around Y only, and is built once in Awake, so a wall rescaled later keeps the old ridge.
public class RockWall : MonoBehaviour
{
    // Ridge base width as a multiple of the wall depth (thicker than the box it replaces).
    const float WidthFactor = 1.5f;
    // Ridge height as a multiple of the wall height (varies +-20% along the ridge).
    const float HeightFactor = 1.2f;
    // Metres between cross-section rings along the wall.
    const float RingSpacing = 0.4f;
    // Points per cross-section, from the ground on one side, over the top, to the ground on the other side.
    const int ProfilePoints = 11;
    // Noise displacement of the surface, as a share of the wall depth.
    const float Roughness = 0.14f;
    // Metres at each end over which the ridge closes down.
    const float EndTaper = 0.7f;

    [Tooltip("Metres of wall per texture repeat")]
    [SerializeField] float tileSize = 2f;

    readonly List<Mesh> built = new List<Mesh>(2);

    void Awake() => Build(GetComponent<MeshFilter>(), tileSize, built);

    void OnDestroy()
    {
        foreach (Mesh mesh in built) if (mesh != null) Destroy(mesh);
    }

    // Adds the meshes it makes (the ridge and its shadow caster) to "made", so the caller can destroy them.
    public static void Build(MeshFilter mf, float tileSize, List<Mesh> made)
    {
        if (mf == null) return;

        Transform wall = mf.transform;
        Vector3 s = wall.lossyScale;
        bool alongX = s.x >= s.z;
        float length = alongX ? s.x : s.z;
        float depth = alongX ? s.z : s.x;
        float height = s.y;
        float groundY = -height * 0.5f - 0.05f; // sunk a little so no gap shows on uneven ground

        // Same wall, same look: seeds come from the world position.
        Vector3 pos = wall.position;
        float seedA = Mathf.Repeat(pos.x * 0.173f + pos.z * 0.311f, 100f);
        float seedB = Mathf.Repeat(pos.x * 0.291f + pos.z * 0.127f + 31f, 100f);
        float seedC = Mathf.Repeat(pos.x * 0.211f + pos.z * 0.253f + 57f, 100f);
        float seedD = Mathf.Repeat(pos.x * 0.137f + pos.z * 0.349f + 83f, 100f);

        float width = depth * WidthFactor;
        float ext = depth * 0.25f;
        float start = -length * 0.5f - ext;
        float span = length + 2f * ext;
        int rings = Mathf.Max(3, Mathf.CeilToInt(span / RingSpacing)) + 1;
        int P = ProfilePoints;

        // Ring vertices, plus two end-centre points at ground level for the caps.
        var pts = new Vector3[rings * P + 2];
        for (int i = 0; i < rings; i++)
        {
            float a0 = start + span * i / (rings - 1);
            float fromEnd = Mathf.Min(a0 - start, start + span - a0);
            float taper = Mathf.Lerp(0.35f, 1f, Mathf.SmoothStep(0f, 1f, fromEnd / EndTaper));
            float htop = height * HeightFactor * (0.8f + 0.4f * Mathf.PerlinNoise(seedA + a0 * 0.35f, seedB));
            for (int j = 0; j < P; j++)
            {
                float theta = Mathf.PI * j / (P - 1);
                float cs = Mathf.Cos(theta), sn = Mathf.Sin(theta);
                // Superellipse profile: steep sides, broad top.
                float across = width * 0.5f * Mathf.Sign(cs) * Mathf.Pow(Mathf.Abs(cs), 0.6f);
                float up = htop * Mathf.Pow(Mathf.Abs(sn), 0.6f);
                bool ground = j == 0 || j == P - 1;
                if (ground) up = 0f;
                else
                {
                    // Push along the 2D profile normal; a second, finer octave breaks up the smooth bumps.
                    Vector2 n = new Vector2(across / (width * 0.5f), up / htop).normalized;
                    float d = (Mathf.PerlinNoise(seedC + a0 * 1.1f, seedD + theta * 1.7f) - 0.5f) * 2f * Roughness
                            + (Mathf.PerlinNoise(seedC + 50f + a0 * 2.53f, seedD + 50f + theta * 3.91f) - 0.5f) * 2f * Roughness * 0.4f;
                    across += n.x * d * depth * taper;
                    up += n.y * d * depth * taper;
                }
                across *= taper;
                up = Mathf.Max(0f, up * taper);
                // Jitter along the wall so rings do not look like slices.
                float a = a0 + (Mathf.PerlinNoise(seedC + 20f + a0 * 1.3f, seedD + 20f + theta * 2.1f) - 0.5f) * 0.24f;
                float y = groundY + up;
                pts[i * P + j] = alongX ? new Vector3(a, y, across) : new Vector3(across, y, a);
            }
        }
        int c0 = rings * P, c1 = c0 + 1;
        float cy = groundY;
        pts[c0] = alongX ? new Vector3(start, cy, 0f) : new Vector3(0f, cy, start);
        pts[c1] = alongX ? new Vector3(start + span, cy, 0f) : new Vector3(0f, cy, start + span);

        // Triangles are wound clockwise seen from outside (Unity front face). Mapping along/across to z/x
        // mirrors the layout, so that case flips the order.
        var tri = new int[(rings - 1) * (P - 1) * 6 + 2 * (P - 1) * 3];
        int t = 0;
        for (int i = 0; i < rings - 1; i++)
        {
            for (int j = 0; j < P - 1; j++)
            {
                int p00 = i * P + j, p10 = p00 + P, p01 = p00 + 1, p11 = p10 + 1;
                AddTri(tri, ref t, p00, p10, p01, alongX);
                AddTri(tri, ref t, p10, p11, p01, alongX);
            }
        }
        int last = (rings - 1) * P;
        for (int j = 0; j < P - 1; j++)
        {
            AddTri(tri, ref t, c0, j, j + 1, alongX);
            AddTri(tri, ref t, c1, last + j + 1, last + j, alongX);
        }

        // Un-weld so every triangle has its own vertices: flat shading gives the faceted rock look.
        var fv = new Vector3[tri.Length];
        var idx = new int[tri.Length];
        for (int k = 0; k < tri.Length; k++) { fv[k] = pts[tri[k]]; idx[k] = k; }

        var m = new Mesh { name = "RockWall" };
        if (fv.Length > 65000) m.indexFormat = IndexFormat.UInt32;
        m.vertices = fv;
        m.triangles = idx;
        m.RecalculateNormals();

        // UVs in metres, like WorldUV: the two axes come from the dominant axis of the vertex normal.
        Vector3[] v = m.vertices;
        Vector3[] normals = m.normals;
        var uvs = new Vector2[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            Vector3 p = v[i], nrm = normals[i];
            float ax = Mathf.Abs(nrm.x), ay = Mathf.Abs(nrm.y), az = Mathf.Abs(nrm.z);
            Vector2 uv;
            if (ax >= ay && ax >= az) uv = new Vector2(p.z, p.y);
            else if (ay >= az) uv = new Vector2(p.x, p.z);
            else uv = new Vector2(p.x, p.y);
            uvs[i] = uv / tileSize;
        }
        m.uv = uvs;
        m.RecalculateBounds();
        m.RecalculateTangents();

        // The child has world scale 1 (walls only rotate around Y), so the mesh above is in metres.
        var go = new GameObject("Rocks");
        go.transform.SetParent(wall, false);
        go.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
        go.AddComponent<MeshFilter>().sharedMesh = m;
        MeshRenderer wallMr = wall.GetComponent<MeshRenderer>();
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        if (wallMr != null)
        {
            mr.sharedMaterial = wallMr.sharedMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;   // the welded copy below casts it
            mr.receiveShadows = wallMr.receiveShadows;
            wallMr.enabled = false;
        }

        // The ridge is wider than the box; widen the collider across the wall (slightly inside the visual,
        // so you bump into rock, not air). Size is in the cube's local units.
        BoxCollider box = wall.GetComponent<BoxCollider>();
        if (box != null)
        {
            Vector3 size = box.size;
            if (alongX) size.z = WidthFactor * 0.9f; else size.x = WidthFactor * 0.9f;
            box.size = size;
        }
        made.Add(m);

        // The shadow pass shrinks a mesh along its normals (normal bias). The un-welded facets above would come apart
        // and leak speckles of light into the shadow, so a welded, smooth-normal copy casts it instead.
        if (wallMr == null || wallMr.shadowCastingMode == ShadowCastingMode.Off) return;
        var sm = new Mesh { name = "RockWallShadow" };
        sm.vertices = pts;
        sm.triangles = tri;
        sm.RecalculateNormals();
        sm.RecalculateBounds();
        made.Add(sm);

        var shadow = new GameObject("RockShadow");
        shadow.transform.SetParent(go.transform, false);
        shadow.AddComponent<MeshFilter>().sharedMesh = sm;
        MeshRenderer sr = shadow.AddComponent<MeshRenderer>();
        sr.sharedMaterial = wallMr.sharedMaterial;
        sr.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
    }


    static void AddTri(int[] tri, ref int t, int a, int b, int c, bool alongX)
    {
        tri[t++] = a;
        tri[t++] = alongX ? b : c;
        tri[t++] = alongX ? c : b;
    }
}

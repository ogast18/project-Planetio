using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Turns a box wall into one continuous, wild rock ridge. The wall keeps its BoxCollider (widened to match the ridge)
// for gameplay and the NavGrid; its own renderer is switched off and a child "Rocks" object shows a procedural,
// flat-shaded ridge mesh. The ridge is made of blocks of different height, lean and bulge with creases between them,
// with ledges, a meandering crest and low rubble at the foot. The same wall in the same scene always gets the same ridge.
// Gameplay rule: below about 1.2 m the faces stay between 0.15 inside and 0.35 outside the collider, and the crest never
// drops under bullet height, so nobody hits air, drives through rock or sees a gap to shoot through.
// shortcut: the wall must be rotated around Y only, and is built once in Awake, so a wall rescaled later keeps the old ridge.
public class RockWall : MonoBehaviour
{
    // Ridge base width as a multiple of the wall depth (thicker than the box it replaces).
    const float WidthFactor = 1.5f;
    // Metres between cross-section rings along the wall.
    const float RingSpacing = 0.45f;
    // Points of a cross-section: 7 per side, from the rubble on one side, over the crest, to the other.
    const int SidePoints = 7;
    const int ProfilePoints = SidePoints * 2;
    // Metres a face may go inside / outside the collider at bullet and vehicle height.
    const float Inside = 0.14f;
    const float Outside = 0.34f;
    // Crest height as a multiple of the box top: the lowest and highest it goes, a block's range and the extra of a peak.
    const float LowTop = 0.93f;
    const float HighTop = 1.7f;
    const float BlockRise = 0.6f;
    const float PeakRise = 0.3f;
    // Length of one rock block, in metres (longer on thicker walls).
    const float BlockMin = 0.9f;
    const float BlockMax = 4f;
    // Loose stones per metre of wall.
    const float Stones = 1.5f;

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
        Vector3 pos = wall.position;
        float groundY = -pos.y - 0.03f;   // the walls stand on the map's ground at y = 0, whatever their box does

        // Same wall in the same level, same look: the seed comes from the scene and the world position.
        var rng = new System.Random(GroundCover.Seed(wall.gameObject.scene.name + pos.ToString("F1")));
        float seed = (float)rng.NextDouble() * 100f;

        float half = depth * WidthFactor * 0.9f * 0.5f;   // half the widened collider, see below
        float boxTop = pos.y + height * 0.5f;
        float low = Mathf.Max(1.05f, boxTop * LowTop);
        float ext = 0.22f;
        float end = length * 0.5f;
        float grain = 1.5f / (depth + 0.5f);   // thicker walls get broader shapes

        // Cut the wall into blocks. Each has its own height, bulge, lean and crest shift.
        var cuts = new List<float> { -end };
        float shortest = BlockMin / grain, longest = BlockMax / grain;
        for (float c = -end + Range(rng, shortest, longest); c < end - shortest; c += Range(rng, shortest, longest)) cuts.Add(c);
        cuts.Add(end);
        var blocks = new Vector4[cuts.Count - 1];
        for (int k = 0; k < blocks.Length; k++)
            blocks[k] = new Vector4((float)rng.NextDouble(), Range(rng, -1f, 1f), Range(rng, -1f, 1f), Range(rng, -1f, 1f));
        var joints = new float[cuts.Count];   // how deep each joint is: some blocks nearly run into the next
        for (int k = 0; k < joints.Length; k++) joints[k] = Range(rng, 0.1f, 1f);

        // Ring positions along the wall: one at every cut (the crease), evenly spaced in between, and one past each end.
        var at = new List<float> { -end - ext };
        for (int k = 0; k < blocks.Length; k++)
        {
            int parts = Mathf.Max(1, Mathf.RoundToInt((cuts[k + 1] - cuts[k]) / RingSpacing));
            for (int i = 0; i < parts; i++) at.Add(Mathf.Lerp(cuts[k], cuts[k + 1], (float)i / parts));
        }
        at.Add(end);
        at.Add(end + ext);

        int rings = at.Count;
        int P = ProfilePoints;

        // Ring vertices, plus two end-centre points for the caps.
        var pts = new Vector3[rings * P + 2];
        var across = new float[SidePoints];
        var up = new float[SidePoints];
        int block = 0;
        for (int i = 0; i < rings; i++)
        {
            float a = at[i];
            while (block < blocks.Length - 1 && a >= cuts[block + 1]) block++;
            Vector4 b = blocks[block];
            float u = (a + (alongX ? pos.x : pos.z)) * grain;   // from world metres, so the noise does not restart

            // 1 at a joint between two blocks, 0 half a metre away from it.
            float crease = 0f;
            for (int k = 1; k < cuts.Count - 1; k++)
                crease = Mathf.Max(crease, joints[k] * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(a - cuts[k]) / 0.5f)));
            bool past = i == 0 || i == rings - 1;

            float top = boxTop * (1f + BlockRise * b.x * b.x + 0.3f * (Noise(seed, u * 0.8f, 1f) - 0.5f));
            top += boxTop * PeakRise * Mathf.Clamp01((Noise(seed, u * 0.55f, 2f) - 0.6f) / 0.25f);
            top = Mathf.Lerp(top, low, Mathf.Max(crease * 0.75f, 1f - Mathf.Clamp01((end - Mathf.Abs(a)) / 0.9f)));
            top = Mathf.Clamp(top, low, Mathf.Max(low, boxTop * HighTop));
            if (past) top = low * 0.7f;

            float meander = half * (0.6f * (Noise(seed, u * 0.45f, 3f) - 0.5f) * 2f + 0.25f * b.w);
            float lean = 0.3f * b.z + 0.5f * (Noise(seed, u * 0.35f, 4f) - 0.5f);

            for (int side = 0; side < 2; side++)
            {
                float sign = side == 0 ? 1f : -1f;
                float o = side * 37f + 5f;
                float y3 = Mathf.Min(1.12f, top * 0.74f);
                float pinch = crease * 0.3f;
                float bulge = 0.12f * b.y;

                // Rubble apron, toe.
                across[0] = half + 0.22f + 0.55f * Noise(seed, u * 0.8f, o);
                up[0] = 0f;
                across[1] = half + 0.06f + 0.28f * Noise(seed, u * 1f, o + 1f);
                up[1] = 0.08f + 0.2f * Noise(seed, u * 1.2f, o + 2f);
                // The faces at bullet and vehicle height: held close to the collider.
                across[2] = half + Mathf.Clamp(Mathf.Lerp(-Inside, Outside, Contrast(Noise(seed, u * 0.8f, o + 3f))) + bulge - pinch, -Inside, Outside);
                up[2] = y3 * (0.42f + 0.25f * Noise(seed, u * 1f, o + 4f));
                across[3] = half + Mathf.Clamp(Mathf.Lerp(-Inside, Outside, Contrast(Noise(seed, u * 0.7f, o + 5f))) + bulge - pinch, -Inside, Outside);
                up[3] = y3;
                // A ledge where the block is tall enough to have one.
                float ledge = (top > 1.6f ? 0.32f : 0.06f) * Contrast(Noise(seed, u * 0.6f, o + 6f));
                across[4] = across[3] - 0.03f - ledge;
                up[4] = y3 + 0.04f + 0.08f * Noise(seed, u * 1.2f, o + 7f);
                // Shoulder, sometimes an outcrop that hangs out above the drive height.
                up[5] = Mathf.Lerp(up[4], top, 0.55f + 0.35f * Noise(seed, u * 0.8f, o + 8f));
                across[5] = across[4] * (0.65f + 0.35f * Noise(seed, u * 0.8f, o + 9f));
                float outcrop = Mathf.Clamp01((Noise(seed, u * 0.55f, o + 10f) - 0.62f) / 0.2f);
                if (up[5] > 1.35f) across[5] = Mathf.Lerp(across[5], half + 0.3f, outcrop);
                // Crest: two uneven edges, so the top is broken instead of round.
                across[6] = half * 0.3f;
                up[6] = top * (0.82f + 0.18f * Contrast(Noise(seed, u * 0.9f, o + 11f)));
                up[6] = Mathf.Max(up[6], up[4] + 0.02f);

                for (int j = 0; j < SidePoints; j++)
                {
                    float x = sign * across[j];
                    if (j == SidePoints - 1) x += meander;
                    else if (j >= 5) x += meander * 0.6f;
                    x += lean * Mathf.Clamp01((up[j] - 1.15f) / 0.9f);
                    float y = up[j];
                    if (past && j > 0) x *= 0.6f;
                    else if (Mathf.Abs(a) > end - 0.01f && j > 0) x *= 0.85f;   // rounds the end, still within Inside
                    // Jitter along the wall so rings do not look like slices.
                    float along = a + (j > 0 && !past ? (Noise(seed, u * 1.3f, o + 20f + j * 0.3f) - 0.5f) * 0.36f : 0f);
                    int index = i * P + (side == 0 ? j : P - 1 - j);
                    pts[index] = alongX ? new Vector3(along, groundY + y, x) : new Vector3(x, groundY + y, along);
                }
            }
        }
        int c0 = rings * P, c1 = c0 + 1;
        float capY = groundY + low * 0.3f;
        float capA = end + ext + 0.08f;
        pts[c0] = alongX ? new Vector3(-capA, capY, 0f) : new Vector3(0f, capY, -capA);
        pts[c1] = alongX ? new Vector3(capA, capY, 0f) : new Vector3(0f, capY, capA);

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
        var fv = new List<Vector3>(tri.Length);
        for (int k = 0; k < tri.Length; k++) fv.Add(pts[tri[k]]);

        // Loose stones lying against the foot. Low and flat: they are only looked at.
        int stones = Mathf.RoundToInt(length * Stones);
        for (int i = 0; i < stones; i++)
        {
            float a = Range(rng, -end, end);
            float x = (rng.Next(2) == 0 ? 1f : -1f) * (half + Range(rng, 0.25f, 0.85f));
            float r = Range(rng, 0.06f, 0.2f) * (rng.Next(6) == 0 ? 1.5f : 1f);
            var centre = alongX ? new Vector3(a, groundY + r * 0.15f, x) : new Vector3(x, groundY + r * 0.15f, a);
            AddStone(fv, centre, r, rng);
        }

        var idx = new int[fv.Count];
        for (int k = 0; k < idx.Length; k++) idx[k] = k;

        var m = new Mesh { name = "RockWall" };
        if (fv.Count > 65000) m.indexFormat = IndexFormat.UInt32;
        m.SetVertices(fv);
        m.triangles = idx;
        m.RecalculateNormals();

        // UVs in metres, like WorldUV: the two axes come from the dominant axis of the vertex normal.
        Vector3[] normals = m.normals;
        var uvs = new Vector2[fv.Count];
        for (int i = 0; i < uvs.Length; i++)
        {
            Vector3 p = fv[i] + new Vector3(pos.x, 0f, pos.z), nrm = normals[i];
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
        m.UploadMeshData(true);   // nothing reads it again: drop the CPU copy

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
        sm.UploadMeshData(true);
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

    // A squashed, uneven octahedron: eight flat facets are enough for a pebble-sized stone.
    static void AddStone(List<Vector3> into, Vector3 centre, float r, System.Random rng)
    {
        float yaw = Range(rng, 0f, 90f);
        Quaternion q = Quaternion.Euler(0f, yaw, 0f);
        Vector3 xp = centre + q * new Vector3(r * Range(rng, 0.8f, 1.5f), 0f, 0f);
        Vector3 xn = centre - q * new Vector3(r * Range(rng, 0.8f, 1.5f), 0f, 0f);
        Vector3 zp = centre + q * new Vector3(0f, 0f, r * Range(rng, 0.7f, 1.2f));
        Vector3 zn = centre - q * new Vector3(0f, 0f, r * Range(rng, 0.7f, 1.2f));
        Vector3 yp = centre + new Vector3(r * Range(rng, -0.3f, 0.3f), r * Range(rng, 0.45f, 0.8f), 0f);
        // Only the top half: the bottom would be under the ground.
        into.Add(yp); into.Add(xp); into.Add(zn);
        into.Add(yp); into.Add(zn); into.Add(xn);
        into.Add(yp); into.Add(xn); into.Add(zp);
        into.Add(yp); into.Add(zp); into.Add(xp);
    }

    static float Noise(float seed, float along, float row) => Mathf.PerlinNoise(seed + along, seed * 0.37f + row * 7.31f);

    // Perlin noise stays near the middle; this spreads it towards both ends.
    static float Contrast(float n) => Mathf.Clamp01((n - 0.5f) * 1.9f + 0.5f);

    static float Range(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);
}

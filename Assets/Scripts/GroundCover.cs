using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Scatters the planet's small scenery (grass, stones, plants) over the battle ground. Purely visual: no GameObjects
// and no colliders, only instanced draw calls. MapBuilder adds it. Everything is placed once, in Start, with a seed
// taken from the scene name, so a level always looks the same. The map is split into chunks so the camera culls what
// it does not see, and each batch is shuffled so lower graphics levels can simply draw the first part of it.
public class GroundCover : MonoBehaviour
{
    // Share of the items drawn on LOW, MEDIUM, HIGH.
    static readonly float[] DensityShare = { 0.3f, 0.65f, 1f };

    const float ChunkSize = 15f;
    const float MudMargin = 0.7f;        // the lake's wet shore reaches this far past the mud
    const float WallMargin = 0.2f;
    const float PatchScale = 0.16f;      // Perlin frequency: patches are a few metres across
    const float ClumpRadius = 0.6f;
    const int MaxPerCall = 1023;         // limit of RenderMeshInstanced

    class Batch
    {
        public Mesh mesh;
        public RenderParams rp;
        public Matrix4x4[] items;
        public int count;
    }

    GroundCoverType[] types;
    Vector2 size;
    Vector3 centre;   // of the scattered area, from the map's centre
    float tallest;    // metres; 0 = as big as the type says
    Batch[] batches;
    MapBuilder map;
    readonly Collider[] hits = new Collider[8];

    public float BuildMilliseconds { get; private set; }

    // The area is usually the whole map; the hangar only scatters around its models, and keeps everything low so no
    // grass blade fills the screen when its camera is down at the ground.
    public void Init(GroundCoverType[] coverTypes, Vector2 areaSize, Vector3 areaCentre = default, float maxHeight = 0f)
    {
        types = coverTypes;
        size = areaSize;
        centre = areaCentre;
        tallest = maxHeight;
    }

#if UNITY_EDITOR
    // For checks in the editor: where every item is, and how long placing them took.
    public void Positions(List<Vector3> into)
    {
        if (batches == null) return;
        foreach (Batch b in batches)
            for (int i = 0; i < b.count; i++) into.Add(b.items[i].GetColumn(3));
    }
#endif

    // ---- Placement (once) ----------------------------------------------------------

    void Start()   // after Obstacles.Start (see its execution order), so nothing grows inside a rock
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        map = GetComponent<MapBuilder>();
        Physics.SyncTransforms();   // walls built this frame must be known to the queries

        var rng = new System.Random(Seed(gameObject.scene.name));
        Vector3 origin = transform.position + centre;
        Vector2 noise = new Vector2(Range(rng, 0f, 100f), Range(rng, 0f, 100f));
        int cx = Mathf.Max(1, Mathf.CeilToInt(size.x / ChunkSize));
        int cz = Mathf.Max(1, Mathf.CeilToInt(size.y / ChunkSize));

        var built = new List<Batch>();
        var anchors = new List<Vector3>();   // the first kind's positions
        for (int t = 0; t < types.Length; t++)
        {
            GroundCoverType type = types[t];
            if (type == null || type.material == null || !type.material.enableInstancing ||
                type.meshes == null || type.meshes.Length == 0) continue;

            // Which variants each chunk uses; neighbours differ, so few draw calls still look varied.
            int variants = Mathf.Clamp(type.variantsPerChunk, 1, type.meshes.Length);
            var lists = new List<Matrix4x4>[cx * cz * variants];
            var first = new int[cx * cz];
            for (int i = 0; i < first.Length; i++) first[i] = rng.Next(type.meshes.Length);

            int wanted = Mathf.RoundToInt(size.x * size.y * type.perSquareMetre);
            int placed = 0;
            for (int attempt = 0; attempt < wanted * 8 && placed < wanted; attempt++)
            {
                Vector3 p;
                if (anchors.Count > 0 && rng.NextDouble() < type.gatherShare)
                {
                    float a = Range(rng, 0f, Mathf.PI * 2f), d = Range(rng, 0.15f, 0.8f);
                    p = anchors[rng.Next(anchors.Count)] + new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
                }
                else
                {
                    p = origin + new Vector3(Range(rng, -0.5f, 0.5f) * size.x, 0f, Range(rng, -0.5f, 0.5f) * size.y);
                    if (type.patches)
                    {
                        float n = Mathf.PerlinNoise(noise.x + p.x * PatchScale, noise.y + p.z * PatchScale);
                        if (rng.NextDouble() > Mathf.InverseLerp(0.45f, 0.7f, n)) continue;
                    }
                }

                int tuft = 1 + rng.Next(Mathf.Max(1, type.clump));
                for (int k = 0; k < tuft && placed < wanted; k++)
                {
                    Vector3 q = p;
                    if (k > 0) q += new Vector3(Range(rng, -ClumpRadius, ClumpRadius), 0f, Range(rng, -ClumpRadius, ClumpRadius));
                    if (!Free(q)) continue;

                    int x = Mathf.Clamp((int)((q.x - origin.x + size.x * 0.5f) / size.x * cx), 0, cx - 1);
                    int z = Mathf.Clamp((int)((q.z - origin.z + size.y * 0.5f) / size.y * cz), 0, cz - 1);
                    int chunk = z * cx + x;
                    int v = rng.Next(variants);
                    Mesh mesh = type.meshes[(first[chunk] + v) % type.meshes.Length];
                    if (mesh == null) continue;

                    int slot = chunk * variants + v;
                    if (lists[slot] == null) lists[slot] = new List<Matrix4x4>();
                    lists[slot].Add(Pose(type, mesh, q, rng, tallest));
                    if (t == 0) anchors.Add(q);
                    placed++;
                }
            }

            for (int slot = 0; slot < lists.Length; slot++)
            {
                if (lists[slot] == null) continue;
                Mesh mesh = type.meshes[(first[slot / variants] + slot % variants) % type.meshes.Length];
                built.Add(MakeBatch(mesh, type.material, lists[slot], rng));
            }
        }
        batches = built.ToArray();
        BuildMilliseconds = (float)watch.Elapsed.TotalMilliseconds;
    }

    // Inside the playable area, off the mud and not under anything fixed. Moving things and the base (it lands later) don't count.
    bool Free(Vector3 p)
    {
        if (map != null && !map.Contains(p, WallMargin)) return false;
        foreach (Entrance e in Entrance.All)   // the trampled ground in front of a cave or a nest
            if ((e.Exit - p).sqrMagnitude < 4f) return false;
        if (MudZone.IsMud(p, MudMargin)) return false;

        // The box starts just above the ground, whose top is at y = 0.
        var centre = new Vector3(p.x, 0.5f, p.z);
        var half = new Vector3(WallMargin, 0.45f, WallMargin);
        int n = Physics.OverlapBoxNonAlloc(centre, half, hits, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (hits[i].attachedRigidbody == null && hits[i].GetComponentInParent<PlayerBase>() == null) return false;
        return true;
    }

    // Random size, yaw and tilt, with the lowest point of the turned model slightly under the ground.
    static Matrix4x4 Pose(GroundCoverType type, Mesh mesh, Vector3 p, System.Random rng, float tallest)
    {
        float s = Range(rng, type.scale.x, type.scale.y);
        Quaternion rot = Quaternion.Euler(Range(rng, -type.tilt, type.tilt), Range(rng, 0f, 360f), Range(rng, -type.tilt, type.tilt))
                         * Quaternion.Euler(type.layAngle, 0f, 0f);
        float low = 0f, high = mesh.bounds.max.y;
        if (type.layAngle > 0f)
        {
            // Only a laid-over model needs its turned bounds: the others already stand on their origin.
            Bounds b = GeometryUtility.CalculateBounds(Corners(mesh.bounds), Matrix4x4.Rotate(rot));
            low = b.min.y;
            high = b.max.y;
        }
        if (tallest > 0f) s = Mathf.Min(s, tallest / Mathf.Max(0.01f, high - low));
        p.y = -(low + (high - low) * type.sink) * s;
        return Matrix4x4.TRS(p, rot, new Vector3(s, s, s));
    }

    static Vector3[] Corners(Bounds b)
    {
        var c = new Vector3[8];
        for (int i = 0; i < 8; i++)
            c[i] = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, ((i & 4) >> 1) - 1));
        return c;
    }

    static Batch MakeBatch(Mesh mesh, Material material, List<Matrix4x4> list, System.Random rng)
    {
        Matrix4x4[] items = list.ToArray();
        for (int i = items.Length - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }

        var bounds = new Bounds(items[0].GetColumn(3), Vector3.zero);
        float reach = 0f;
        foreach (Matrix4x4 m in items)
        {
            bounds.Encapsulate((Vector3)m.GetColumn(3));
            reach = Mathf.Max(reach, mesh.bounds.size.magnitude * m.lossyScale.x);
        }
        bounds.Expand(2f * reach);

        var rp = new RenderParams(material)
        {
            worldBounds = bounds,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = true,
            lightProbeUsage = LightProbeUsage.BlendProbes,   // without it instances get no ambient light
        };
        return new Batch { mesh = mesh, rp = rp, items = items, count = items.Length };
    }

    // The same seed on every device and run (string.GetHashCode does not promise that).
    public static int Seed(string s)
    {
        int h = 17;
        foreach (char c in s) h = unchecked(h * 31 + c);
        return h;
    }

    static float Range(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

    // ---- Removal and drawing -------------------------------------------------------

    // Removes every item that reaches into the area (X/Z only). The order is kept, so the shuffle stays valid.
    public void Clear(Bounds area)
    {
        if (batches == null) return;
        foreach (Batch b in batches)
        {
            Vector3 e = b.mesh.bounds.extents;
            float radius = Mathf.Max(e.x, e.z);
            int kept = 0;
            for (int i = 0; i < b.count; i++)
            {
                Matrix4x4 m = b.items[i];
                float r = radius * m.lossyScale.x;
                bool inside = Mathf.Abs(m.m03 - area.center.x) < area.extents.x + r &&
                              Mathf.Abs(m.m23 - area.center.z) < area.extents.z + r;
                if (!inside) b.items[kept++] = m;
            }
            b.count = kept;
        }
    }

    void Update()
    {
        if (batches == null) return;
        float share = DensityShare[PerformanceSettings.CurrentGraphics];
        for (int i = 0; i < batches.Length; i++)
        {
            Batch b = batches[i];
            int draw = (int)(b.count * share + 0.5f);
            for (int start = 0; start < draw; start += MaxPerCall)
                Graphics.RenderMeshInstanced(b.rp, b.mesh, 0, b.items, Mathf.Min(MaxPerCall, draw - start), start);
        }
    }
}

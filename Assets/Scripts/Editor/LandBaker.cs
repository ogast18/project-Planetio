using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Bakes a MapLand: from the hand-drawn outline to the barrier line, the distance field and the land, water and rock
// meshes. Done here, in the editor, so erosion and detail cost nothing on the phone. The same asset always bakes the
// same result. Run it from the asset's inspector or Planetio > Bake All Land.
public static class LandBaker
{
    // ---- Grid ----------------------------------------------------------------------
    const float Cell = 0.35f;                    // finest mesh and height cell
    const int Root = 16;                         // cells per side of the coarsest leaf
    const int NX = Root * 28, NZ = Root * 16;    // land from x -78 to 78 and z -37 to 52: what the widest view sees
    const float X0 = -NX * Cell * 0.5f, Z0 = -37f;
    const int ChunkRootsX = 7, ChunkRootsZ = 4;

    // ---- Shape ---------------------------------------------------------------------
    const float OutlineSpacing = 1.2f;           // barrier segment length
    const float Wiggle = 0.6f;                   // metres the outline wanders off the drawn curve (peak to peak)
    const float StrataStep = 1.8f;               // height of one layer of stone
    const float StrataStrength = 0.68f;
    const int Droplets = 90000;
    const float DeepWater = 3f;                  // metres of water that look fully deep

    // ---- Rocks and scrap -----------------------------------------------------------
    const float RockStep = 2.1f;                 // metres of outline per cluster
    const float ScrapStep = 4f;
    const int MaxScrap = 8;

    struct Vertex
    {
        public Vector3 position;
        public sbyte nx, ny, nz, nw;
        public Color32 color;
    }

    class MeshData
    {
        public readonly List<Vertex> vertices = new List<Vertex>();
        public readonly List<ushort> indices = new List<ushort>();
    }

    // Everything known about one bake.
    class Work
    {
        public MapLand land;
        public PlanetLandscape look;
        public Vector2[] line;                  // the outline
        public LandEdge[] kinds;                // per segment
        public float[] heights;                 // per segment
        public float[] d, h, rock;              // per grid point: metres outside the outline, height, rock share
        public float[] sea;                     // per grid point: share of the sea profile
        public float[] drop;                    // and of the canyon and sea profiles together
        public Vector2 noise;
        public Vector3 sun;                     // towards it
    }

    [MenuItem("Planetio/Bake All Land")]
    static void BakeAll()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:MapLand"))
            Bake(AssetDatabase.LoadAssetAtPath<MapLand>(AssetDatabase.GUIDToAssetPath(guid)));
    }

    public static void Bake(MapLand land)
    {
        if (land == null || land.planet == null || land.points == null || land.points.Length < 3)
        {
            Debug.LogError("LandBaker: the asset needs a planet and at least three points.", land);
            return;
        }
        PlanetLandscape look = land.planet.landscape;
        if (look.land == null || look.landLow == null || look.water == null || look.rocks == null || look.rocks.Length == 0)
        {
            Debug.LogError("LandBaker: the planet's landscape needs its three materials and its rocks.", land.planet);
            return;
        }

        var rng = new System.Random(land.seed);
        var w = new Work { land = land, look = look, noise = new Vector2(Range(rng, 0f, 200f), Range(rng, 0f, 200f)) };
        PlanetLight light = land.planet.lighting;
        w.sun = -(Quaternion.Euler(light.sunElevation, light.sunHeading, 0f) * Vector3.forward);

        BuildOutline(w);
        BuildField(w);
        BuildHeights(w);
        Erode(w, rng);
        AddDetail(w);
        CutEntrances(w);
        BuildRockShare(w);

        MeshData[] high = Triangulate(w, 1), low = Triangulate(w, 2);
        int ground = 0;
        foreach (MeshData m in high) ground += m.indices.Count / 3;
        ScatterRocks(w, high, low, new System.Random(land.seed + 1));
        Debug.Log("LandBaker: terrain alone " + ground + " triangles on HIGH.");
        MeshData water = BuildWater(w);
        land.scrap = PlaceScrap(w, new System.Random(land.seed + 2));

        Save(w, high, low, water);
        SetUpMaterials(land.planet);
    }

    // ---- Outline -------------------------------------------------------------------

    static void BuildOutline(Work w)
    {
        LandPoint[] c = w.land.points;
        int n = c.Length;
        var dense = new List<Vector2>();
        var from = new List<float>();   // control index + share of the way to the next
        for (int i = 0; i < n; i++)
        {
            Vector2 p0 = c[(i + n - 1) % n].position, p1 = c[i].position, p2 = c[(i + 1) % n].position, p3 = c[(i + 2) % n].position;
            for (int s = 0; s < 24; s++)
            {
                float t = s / 24f, t2 = t * t, t3 = t2 * t;
                // Catmull-Rom: passes through every control point.
                dense.Add(0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3));
                from.Add(i + t);
            }
        }

        float total = 0f;
        for (int i = 0; i < dense.Count; i++) total += Vector2.Distance(dense[i], dense[(i + 1) % dense.Count]);
        int count = Mathf.RoundToInt(total / OutlineSpacing);
        float spacing = total / count;

        w.line = new Vector2[count];
        w.kinds = new LandEdge[count];
        w.heights = new float[count];
        float walked = 0f, next = 0f;
        int made = 0;
        for (int i = 0; i < dense.Count && made < count; i++)
        {
            Vector2 a = dense[i], b = dense[(i + 1) % dense.Count];
            float length = Vector2.Distance(a, b);
            while (made < count && next <= walked + length)
            {
                float t = length > 0f ? (next - walked) / length : 0f;
                Vector2 dir = (b - a).normalized;
                var outward = new Vector2(dir.y, -dir.x);
                float shift = (Mathf.PerlinNoise(w.noise.x + next * 0.3f, w.noise.y) - 0.5f) * Wiggle;
                w.line[made] = Vector2.Lerp(a, b, t) + outward * shift;
                int k = (int)from[i];
                float share = from[i] - k;
                w.kinds[made] = c[k].edge;
                w.heights[made] = c[(k + 1) % n].edge == c[k].edge ? Mathf.Lerp(c[k].height, c[(k + 1) % n].height, share) : c[k].height;
                made++;
                next += spacing;
            }
            walked += length;
        }

        float area = 0f;
        for (int i = 0; i < count; i++)
        {
            Vector2 a = w.line[i], b = w.line[(i + 1) % count];
            area += a.x * b.y - b.x * a.y;
        }
        if (area < 0f) Debug.LogError("LandBaker: the points of '" + w.land.name + "' run clockwise; reverse them.", w.land);
        Debug.Log("LandBaker: " + w.land.name + " playable area " + (area * 0.5f).ToString("0") + " m2, " + count + " segments.");
    }

    static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
        return (p - a - ab * t).magnitude;
    }

    static bool Inside(Vector2 p, Vector2[] line)
    {
        bool inside = false;
        for (int i = 0, j = line.Length - 1; i < line.Length; j = i++)
        {
            Vector2 a = line[i], b = line[j];
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
        }
        return inside;
    }

    static void BuildField(Work w)
    {
        MapLand land = w.land;
        land.fieldWidth = Mathf.RoundToInt(64f / MapLand.FieldCell) + 1;
        land.fieldHeight = Mathf.RoundToInt(44f / MapLand.FieldCell) + 1;
        land.field = new byte[land.fieldWidth * land.fieldHeight];
        for (int j = 0; j < land.fieldHeight; j++)
            for (int i = 0; i < land.fieldWidth; i++)
            {
                var p = new Vector2((i - (land.fieldWidth - 1) * 0.5f) * MapLand.FieldCell,
                                    (j - (land.fieldHeight - 1) * 0.5f) * MapLand.FieldCell);
                float best = float.MaxValue;
                for (int s = 0; s < w.line.Length; s++)
                    best = Mathf.Min(best, SegmentDistance(p, w.line[s], w.line[(s + 1) % w.line.Length]));
                if (!Inside(p, w.line)) best = -best;
                land.field[j * land.fieldWidth + i] = (byte)Mathf.Clamp(Mathf.RoundToInt(best / MapLand.FieldStep + MapLand.FieldZero), 0, 255);
            }

        land.outline = w.line;
        land.openEdge = new bool[w.line.Length];
        for (int i = 0; i < w.line.Length; i++) land.openEdge[i] = w.kinds[i] == LandEdge.Canyon || w.kinds[i] == LandEdge.Sea;
    }

    // ---- Heights -------------------------------------------------------------------

    static int At(int i, int j) => j * (NX + 1) + i;
    static Vector2 Point(int i, int j) => new Vector2(X0 + i * Cell, Z0 + j * Cell);

    static void BuildHeights(Work w)
    {
        int size = (NX + 1) * (NZ + 1);
        w.d = new float[size];
        w.h = new float[size];
        w.sea = new float[size];
        w.drop = new float[size];
        int segments = w.line.Length;
        var dist = new float[segments];
        var nearest = new float[4];
        var weightSum = new float[4];
        var heightSum = new float[4];

        for (int j = 0; j <= NZ; j++)
            for (int i = 0; i <= NX; i++)
            {
                Vector2 p = Point(i, j);
                float best = float.MaxValue;
                for (int k = 0; k < 4; k++) { nearest[k] = float.MaxValue; weightSum[k] = 0f; heightSum[k] = 0f; }
                for (int s = 0; s < segments; s++)
                {
                    float v = SegmentDistance(p, w.line[s], w.line[(s + 1) % segments]);
                    dist[s] = v;
                    int k = (int)w.kinds[s];
                    if (v < nearest[k]) nearest[k] = v;
                    if (v < best) best = v;
                }
                float d = Inside(p, w.line) ? -best : best;
                w.d[At(i, j)] = d;
                if (d <= 0f) continue;

                // Heights are averaged over the nearby segments of each kind, so they change gently along the edge.
                for (int s = 0; s < segments; s++)
                {
                    int k = (int)w.kinds[s];
                    float g = Mathf.Exp(-(dist[s] - nearest[k]) / 2.5f);
                    weightSum[k] += g;
                    heightSum[k] += g * w.heights[s];
                }

                float blend = 3f + 0.35f * d, total = 0f, h = 0f;
                for (int k = 0; k < 4; k++)
                {
                    float g = Mathf.Clamp01(1f - (nearest[k] - best) / blend);
                    if (g <= 0f) continue;
                    g *= g * g;
                    h += g * Profile(w, (LandEdge)k, p, d, heightSum[k] / weightSum[k]);
                    total += g;
                    if (k == (int)LandEdge.Sea) w.sea[At(i, j)] = g;
                    if (k == (int)LandEdge.Sea || k == (int)LandEdge.Canyon) w.drop[At(i, j)] += g;
                }
                h /= total;
                w.sea[At(i, j)] /= total;
                w.drop[At(i, j)] /= total;
                w.h[At(i, j)] = Strata(w, p, d, h);
            }
    }

    // Height at d metres past one kind of edge.
    static float Profile(Work w, LandEdge kind, Vector2 p, float d, float height)
    {
        // Spurs and gullies: the distance itself is bent, more farther from the edge.
        float bent = d + (Fbm(w, p, 0.2f, 0f) - 0.5f) * 5f * Smooth(0.3f, 3f, d);
        bent = Mathf.Max(bent, d * 0.35f);
        switch (kind)
        {
            case LandEdge.Mountain:
            {
                // A talus fan at the foot, a cliff face, then ridges with higher peaks behind.
                float foot = 0.9f * Smooth(0f, 1.1f, d);
                float face = height * 0.4f * Smooth(1f, 3.6f, bent);
                float mass = height * 0.55f * Smooth(2.5f, 10f, bent) * (0.2f + 0.95f * Ridged(w, p, 0.085f, 11f));
                float peaks = height * 0.55f * Smooth(8f, 24f, d) * Ridged(w, p, 0.042f, 47f);
                return foot + face + mass + peaks;
            }
            case LandEdge.Canyon:
            {
                // Drops at once past the lip, in ledges; the other side rises again far out.
                float steep = 0.6f + 0.8f * Fbm(w, p, 0.11f, 23f);
                float k = Mathf.Clamp01(bent * steep / 2.6f);
                float steps = k * 3f, floor = Mathf.Floor(steps);
                float drop = Mathf.Lerp(k, (floor + Smooth(0.35f, 1f, steps - floor)) / 3f, 0.8f);
                drop = Mathf.Max(drop, Mathf.Min(0.12f, d * 0.4f));
                float width = 7f + 9f * Fbm(w, p, 0.07f, 31f);
                float far = Smooth(width, width + 4f, bent);
                float hills = -0.6f + 3.5f * Ridged(w, p, 0.05f, 67f) * Smooth(width + 2f, width + 12f, bent);
                float down = -height * drop + (Fbm(w, p, 0.3f, 3f) - 0.5f) * 1.8f * Smooth(1f, 4f, bent);
                return Mathf.Lerp(down, hills, far);
            }
            case LandEdge.Sea:
            {
                // A low cliff into the water, a few stacks of rock off the shore, then deep.
                float cliff = -3.4f * Smooth(0f, 1.7f, bent * (0.7f + 0.6f * Fbm(w, p, 0.15f, 5f)));
                cliff = Mathf.Min(cliff, -Mathf.Min(0.4f, d * 0.9f));
                float deep = -2.5f * Smooth(2.5f, 11f, bent);
                // Round knolls, not ridges: sharp noise gave star-shaped shards that the coarse underwater mesh cut into facets.
                float stacks = Smooth(0.6f, 0.85f, Noise(w, p, 0.3f, 83f)) * 4.3f * Smooth(2.5f, 4.5f, d) * (1f - Smooth(9f, 16f, d));
                return cliff + deep + stacks;
            }
            default:
            {
                // Scrap: a broken bank that the heaps are buried in, with rubble hills behind.
                float bank = height * Smooth(0f, 1.5f, bent) * (0.55f + 0.9f * Fbm(w, p, 0.3f, 13f));
                bank = Mathf.Max(bank, Mathf.Min(0.35f, d * 0.6f));
                return bank + 4f * Smooth(5f, 16f, d) * Ridged(w, p, 0.07f, 29f);
            }
        }
    }

    // Layers of stone: flat ledges with steep risers between them.
    static float Strata(Work w, Vector2 p, float d, float h)
    {
        float shift = Fbm(w, p, 0.09f, 53f) * 2.5f;
        float steps = (h + shift) / StrataStep, floor = Mathf.Floor(steps);
        float layered = (floor + Smooth(0.45f, 0.95f, steps - floor)) * StrataStep - shift;
        return Mathf.Lerp(h, layered, StrataStrength * Smooth(1f, 2.8f, d));
    }

    // Water erosion (droplets carve gullies and drop fans at the foot), then loose material slides off the steepest
    // slopes. The strip along the outline is left alone, so the visible foot stays where the barrier is.
    static void Erode(Work w, System.Random rng)
    {
        float[] h = w.h;
        var mask = new float[h.Length];
        for (int k = 0; k < h.Length; k++) mask[k] = Smooth(0.9f, 2.8f, w.d[k]);

        for (int n = 0; n < Droplets; n++)
        {
            float x = Range(rng, 1f, NX - 2f), y = Range(rng, 1f, NZ - 2f);
            float dx = 0f, dy = 0f, speed = 1f, water = 1f, sediment = 0f;
            for (int life = 0; life < 40; life++)
            {
                int i = (int)x, j = (int)y, k = At(i, j);
                float u = x - i, v = y - j;
                float a = h[k], b = h[k + 1], c = h[k + NX + 1], e = h[k + NX + 2];
                float old = a * (1 - u) * (1 - v) + b * u * (1 - v) + c * (1 - u) * v + e * u * v;
                dx = dx * 0.1f - ((b - a) * (1 - v) + (e - c) * v) * 0.9f;
                dy = dy * 0.1f - ((c - a) * (1 - u) + (e - b) * u) * 0.9f;
                float len = Mathf.Sqrt(dx * dx + dy * dy);
                if (len < 1e-6f) break;
                x += dx / len;
                y += dy / len;
                if (x < 1f || y < 1f || x >= NX - 1 || y >= NZ - 1) break;

                float fall = Height(h, x, y) - old;
                float capacity = Mathf.Max(-fall, 0.01f) * speed * water * 2.5f;
                float change = sediment > capacity || fall > 0f
                    ? -(fall > 0f ? Mathf.Min(fall, sediment) : (sediment - capacity) * 0.3f)   // drop
                    : Mathf.Min((capacity - sediment) * 0.3f, -fall);                           // take
                sediment += change;
                change *= mask[k];
                h[k] -= change * (1 - u) * (1 - v);
                h[k + 1] -= change * u * (1 - v);
                h[k + NX + 1] -= change * (1 - u) * v;
                h[k + NX + 2] -= change * u * v;
                speed = Mathf.Sqrt(Mathf.Max(0f, speed * speed - fall * 4f));
                water *= 0.98f;
            }
        }

        const float Talus = Cell * 2.1f;   // steepest step between neighbours (about 65 degrees)
        var move = new float[h.Length];
        for (int pass = 0; pass < 12; pass++)
        {
            System.Array.Clear(move, 0, move.Length);
            for (int j = 1; j < NZ; j++)
                for (int i = 1; i < NX; i++)
                {
                    int k = At(i, j);
                    for (int s = 0; s < 4; s++)
                    {
                        int o = s == 0 ? k - 1 : s == 1 ? k + 1 : s == 2 ? k - NX - 1 : k + NX + 1;
                        float over = h[k] - h[o] - Talus;
                        if (over <= 0f) continue;
                        float m = over * 0.2f * Mathf.Min(mask[k], mask[o]);
                        move[k] -= m;
                        move[o] += m;
                    }
                }
            for (int k = 0; k < h.Length; k++) h[k] += move[k];
        }
    }

    static void AddDetail(Work w)
    {
        for (int j = 0; j <= NZ; j++)
            for (int i = 0; i <= NX; i++)
            {
                int k = At(i, j);
                float amount = Smooth(0.4f, 1.8f, w.d[k]);
                if (amount <= 0f) continue;
                Vector2 p = Point(i, j);
                w.h[k] += ((Ridged(w, p, 0.5f, 91f) - 0.5f) * 0.45f + (Noise(w, p, 1.7f, 97f) - 0.5f) * 0.12f) * amount;
            }
    }

    // ---- Entrances -----------------------------------------------------------------

    // Flat ground each entrance model needs: full width, and depth behind its pivot (metres).
    static Vector2 Niche(EntranceKind kind) => kind == EntranceKind.Cave ? new Vector2(5.4f, 7.5f)
                                             : kind == EntranceKind.BigCave ? new Vector2(7.2f, 8.5f) : new Vector2(5.4f, 2.6f);

    // p in an entrance's frame: x to its side, y = metres behind the pivot (into the land).
    static Vector2 Local(LandEntrance e, Vector2 p)
    {
        float a = e.heading * Mathf.Deg2Rad;
        var forward = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
        Vector2 d = p - e.position;
        return new Vector2(d.x * forward.y - d.y * forward.x, -Vector2.Dot(d, forward));
    }

    // 1 = inside the niche of an entrance, fading out to its sides and end.
    static float Cut(LandEntrance e, Vector2 p)
    {
        Vector2 niche = Niche(e.kind), q = Local(e, p);
        return (1f - Smooth(niche.x * 0.5f, niche.x * 0.5f + 1.1f, Mathf.Abs(q.x)))
             * (1f - Smooth(niche.y, niche.y + 1.2f, q.y)) * Smooth(-6f, -5f, q.y);
    }

    // A level corridor for the walk out, cut into the slope; the sides and the end stay steep behind the rock.
    static void CutEntrances(Work w)
    {
        if (w.land.entrances == null) return;
        foreach (LandEntrance e in w.land.entrances)
            for (int j = 0; j <= NZ; j++)
                for (int i = 0; i <= NX; i++)
                {
                    float cut = Cut(e, Point(i, j));
                    if (cut > 0f) w.h[At(i, j)] = Mathf.Lerp(w.h[At(i, j)], 0f, cut);
                }
    }

    // True where a boulder or a heap would stand in an entrance or, for boulders, just in front of a cave on the camera's
    // side (it looks from the south). Heaps are big: only their middle has to stay clear, or none would be left.
    static bool BlocksEntrance(Work w, Vector2 p, float radius, bool heap)
    {
        if (w.land.entrances == null) return false;
        foreach (LandEntrance e in w.land.entrances)
        {
            Vector2 niche = Niche(e.kind), q = Local(e, p);
            bool cave = e.kind != EntranceKind.ScrapNest;
            float reach = heap ? radius * 0.6f : radius;
            float side = niche.x * 0.5f + (cave && !heap ? 1.6f : 0.2f);
            if (Mathf.Abs(q.x) < side + reach && q.y > -4f && q.y < niche.y + reach) return true;
            float south = e.position.y - p.y;
            if (cave && !heap && Mathf.Abs(p.x - e.position.x) < 3.5f + radius && south > 0f && south < 6f + radius) return true;
        }
        return false;
    }

    static void BuildRockShare(Work w)
    {
        w.rock = new float[w.h.Length];
        for (int j = 0; j <= NZ; j++)
            for (int i = 0; i <= NX; i++)
            {
                int k = At(i, j);
                float d = w.d[k];
                if (d < -1f) continue;
                Vector2 p = Point(i, j);
                float ragged = d + (Fbm(w, p, 0.7f, 41f) - 0.5f) * 0.9f;
                Vector3 n = Normal(w.h, i, j);
                float steep = Smooth(0.04f, 0.2f, 1f - n.y);
                // The first metre past the outline is stony, so the edge of the playable ground reads at a glance.
                float lip = Smooth(-0.35f, 0.3f, ragged) * (1f - 0.55f * Smooth(1.5f, 4f, d));
                // Away from steep parts: patches of bare stone and patches where sand has settled.
                float patches = Smooth(0.42f, 0.62f, Fbm(w, p, 0.13f, 59f)) * Smooth(0.3f, 1.5f, Mathf.Abs(w.h[k]));
                w.rock[k] = Mathf.Max(Mathf.Max(steep, lip), patches * 0.85f);
                if (d <= 0f) w.rock[k] = Smooth(-0.35f, 0.3f, ragged) * 0.8f;
                // Trodden sand leads out of the caves and nests.
                if (w.land.entrances != null)
                    foreach (LandEntrance e in w.land.entrances) w.rock[k] *= 1f - 0.75f * Cut(e, p);
            }
    }

    // ---- Sampling ------------------------------------------------------------------

    static float Height(float[] grid, float x, float y)
    {
        int i = Mathf.Clamp((int)x, 0, NX - 1), j = Mathf.Clamp((int)y, 0, NZ - 1);
        float u = Mathf.Clamp01(x - i), v = Mathf.Clamp01(y - j);
        int k = At(i, j);
        return Mathf.Lerp(Mathf.Lerp(grid[k], grid[k + 1], u), Mathf.Lerp(grid[k + NX + 1], grid[k + NX + 2], u), v);
    }

    static float Sample(float[] grid, float x, float z) => Height(grid, (x - X0) / Cell, (z - Z0) / Cell);

    static Vector3 Normal(float[] h, int i, int j)
    {
        float l = h[At(Mathf.Max(i - 1, 0), j)], r = h[At(Mathf.Min(i + 1, NX), j)];
        float b = h[At(i, Mathf.Max(j - 1, 0))], f = h[At(i, Mathf.Min(j + 1, NZ))];
        return new Vector3(l - r, 2f * Cell, b - f).normalized;
    }

    static Vector3 NormalAt(Work w, float x, float z)
    {
        float l = Sample(w.h, x - Cell, z), r = Sample(w.h, x + Cell, z);
        float b = Sample(w.h, x, z - Cell), f = Sample(w.h, x, z + Cell);
        return new Vector3(l - r, 2f * Cell, b - f).normalized;
    }

    // 1 = lit and open; less in crevices, at the foot of walls and behind what stands between the point and the sun.
    // Baked, so the mountains need no shadow pass and can never shade the playable ground.
    static float Shade(Work w, Vector3 p, float d)
    {
        // On and next to the playable ground: only a soft contact shade along the foot of the edge.
        if (d <= 0.05f) return Mathf.Lerp(0.8f, 1f, Smooth(0f, 0.9f, -d));

        float open = 0f;
        for (int k = 0; k < 8; k++)
        {
            float a = k * Mathf.PI * 0.25f, rise = 0f;
            for (float r = 0.5f; r < 4f; r *= 1.7f)
                rise = Mathf.Max(rise, (Sample(w.h, p.x + Mathf.Cos(a) * r, p.z + Mathf.Sin(a) * r) - p.y) / r);
            open += 1f / (1f + rise * rise);
        }
        float shade = Mathf.Lerp(0.4f, 1f, open / 8f);

        var flat = new Vector2(w.sun.x, w.sun.z);
        float climb = w.sun.y / flat.magnitude;
        flat.Normalize();
        float hidden = 0f;
        for (float r = 0.6f; r < 24f; r *= 1.25f)
        {
            float over = Sample(w.h, p.x + flat.x * r, p.z + flat.y * r) - (p.y + 0.15f + r * climb);
            hidden = Mathf.Max(hidden, Mathf.Clamp01(over * 1.5f));
        }
        // Deeper is darker: without it a canyon seen from above reads like a hill.
        return shade * Mathf.Lerp(1f, 0.72f, hidden) * Mathf.Lerp(1f, 0.55f, Smooth(0.5f, 7f, -p.y));
    }

    // ---- Mesh ----------------------------------------------------------------------

    static Vertex MakeVertex(Vector3 p, Vector3 n, float r, float g, float b)
    {
        return new Vertex
        {
            position = p,
            nx = (sbyte)Mathf.RoundToInt(n.x * 127f), ny = (sbyte)Mathf.RoundToInt(n.y * 127f),
            nz = (sbyte)Mathf.RoundToInt(n.z * 127f),
            color = new Color(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b), 1f),
        };
    }

    // A quadtree over the grid: small leaves near the outline and where the land bends, big ones on flat ground.
    // detail 1 = HIGH, 2 = half the resolution.
    static MeshData[] Triangulate(Work w, int detail)
    {
        var leaf = new int[NX * NZ];   // per cell: the side of the leaf it belongs to
        for (int j = 0; j < NZ; j += Root)
            for (int i = 0; i < NX; i += Root)
                Split(w, leaf, i, j, Root, detail);

        // Neighbours may differ by one size only, so one extra vertex per edge closes every seam.
        for (bool changed = true; changed;)
        {
            changed = false;
            for (int j = 0; j < NZ; j++)
                for (int i = 0; i < NX; i++)
                {
                    int s = leaf[j * NX + i];
                    int smallest = s;
                    if (i > 0) smallest = Mathf.Min(smallest, leaf[j * NX + i - 1]);
                    if (i < NX - 1) smallest = Mathf.Min(smallest, leaf[j * NX + i + 1]);
                    if (j > 0) smallest = Mathf.Min(smallest, leaf[(j - 1) * NX + i]);
                    if (j < NZ - 1) smallest = Mathf.Min(smallest, leaf[(j + 1) * NX + i]);
                    if (s <= smallest * 2) continue;
                    int x0 = i / s * s, z0 = j / s * s;
                    for (int z = z0; z < z0 + s; z++)
                        for (int x = x0; x < x0 + s; x++) leaf[z * NX + x] = s / 2;
                    changed = true;
                }
        }

        int chunksX = NX / Root / ChunkRootsX, chunksZ = NZ / Root / ChunkRootsZ;
        var chunks = new MeshData[chunksX * chunksZ];
        var index = new Dictionary<int, ushort>[chunks.Length];
        for (int c = 0; c < chunks.Length; c++) { chunks[c] = new MeshData(); index[c] = new Dictionary<int, ushort>(); }

        var ring = new List<ushort>(8);
        for (int j = 0; j < NZ; j++)
            for (int i = 0; i < NX; i++)
            {
                int s = leaf[j * NX + i];
                if (i % s != 0 || j % s != 0) continue;
                int c = j / (Root * ChunkRootsZ) * chunksX + i / (Root * ChunkRootsX);
                bool west = i > 0 && leaf[j * NX + i - 1] < s, east = i + s < NX && leaf[j * NX + i + s] < s;
                bool south = j > 0 && leaf[(j - 1) * NX + i] < s, north = j + s < NZ && leaf[(j + s) * NX + i] < s;

                // Corners and needed edge middles, clockwise seen from above.
                ring.Clear();
                ring.Add(Add(w, chunks[c], index[c], i, j));
                if (west) ring.Add(Add(w, chunks[c], index[c], i, j + s / 2));
                ring.Add(Add(w, chunks[c], index[c], i, j + s));
                if (north) ring.Add(Add(w, chunks[c], index[c], i + s / 2, j + s));
                ring.Add(Add(w, chunks[c], index[c], i + s, j + s));
                if (east) ring.Add(Add(w, chunks[c], index[c], i + s, j + s / 2));
                ring.Add(Add(w, chunks[c], index[c], i + s, j));
                if (south) ring.Add(Add(w, chunks[c], index[c], i + s / 2, j));

                List<ushort> t = chunks[c].indices;
                if (ring.Count == 4)
                {
                    // Split along the diagonal whose ends are closest in height: fewer saw teeth on ridges.
                    Vertex a = chunks[c].vertices[ring[0]], b = chunks[c].vertices[ring[1]];
                    Vertex e = chunks[c].vertices[ring[2]], f = chunks[c].vertices[ring[3]];
                    bool first = Mathf.Abs(a.position.y - e.position.y) <= Mathf.Abs(b.position.y - f.position.y);
                    int o = first ? 0 : 1;
                    t.Add(ring[o]); t.Add(ring[o + 1]); t.Add(ring[o + 2]);
                    t.Add(ring[o]); t.Add(ring[o + 2]); t.Add(ring[(o + 3) % 4]);
                }
                else
                {
                    ushort centre = Add(w, chunks[c], index[c], i + s / 2, j + s / 2);
                    for (int k = 0; k < ring.Count; k++) { t.Add(centre); t.Add(ring[k]); t.Add(ring[(k + 1) % ring.Count]); }
                }
            }
        return chunks;
    }

    static void Split(Work w, int[] leaf, int i, int j, int size, int detail)
    {
        if (size > detail && Needed(w, i, j, size, detail))
        {
            int h = size / 2;
            Split(w, leaf, i, j, h, detail);
            Split(w, leaf, i + h, j, h, detail);
            Split(w, leaf, i, j + h, h, detail);
            Split(w, leaf, i + h, j + h, h, detail);
            return;
        }
        for (int z = j; z < j + size; z++)
            for (int x = i; x < i + size; x++) leaf[z * NX + x] = size;
    }

    static bool Needed(Work w, int i, int j, int size, int detail)
    {
        float near = float.MaxValue, far = float.MinValue;
        float a = w.h[At(i, j)], b = w.h[At(i + size, j)], c = w.h[At(i, j + size)], e = w.h[At(i + size, j + size)];
        float error = 0f, shade = 0f;
        for (int z = 0; z <= size; z++)
            for (int x = 0; x <= size; x++)
            {
                int k = At(i + x, j + z);
                near = Mathf.Min(near, w.d[k]);
                far = Mathf.Max(far, w.d[k]);
                float u = (float)x / size, v = (float)z / size;
                error = Mathf.Max(error, Mathf.Abs(w.h[k] - Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, e, u), v)));
                shade = Mathf.Max(shade, w.rock[k]);
            }
        // The waterline shows every corner of a coarse triangle.
        if (w.sea[At(i, j)] > 0.3f && size > 2 * detail &&
            (a - w.land.seaLevel) * (e - w.land.seaLevel) * 1f <= 0f | (b - w.land.seaLevel) * (c - w.land.seaLevel) <= 0f) return true;
        // Deep inside the playable area the ground is flat sand: the coarsest leaves do.
        if (far < -1.5f) return false;
        // The band where sand turns to rock needs vertices for its ragged border.
        if (near < 0.9f && far > -0.9f) return size > detail * 2 || (detail == 1 && size > 1 && near < 0.3f && far > -0.3f);
        // Land that nothing ever sees from close up stays coarser.
        float reach = near < 10f ? 1f : near < 20f ? 2f : 4f;
        if (size > 4 * detail * reach) return shade > 0.1f || error > 0.15f;
        // The normals come from the fine grid, so small bumps keep their light without their own triangles.
        return size > 2 * detail && error > 0.13f * detail * reach;
    }

    static ushort Add(Work w, MeshData mesh, Dictionary<int, ushort> index, int i, int j)
    {
        int key = At(i, j);
        if (index.TryGetValue(key, out ushort found)) return found;

        float x = X0 + i * Cell, z = Z0 + j * Cell;
        float d = w.d[key];
        if (d > 0.7f && i > 0 && j > 0 && i < NX && j < NZ)
        {
            // Nudged off the grid (the same way in every chunk and detail), so cliffs show no rows and columns.
            x += (Noise(w, new Vector2(x, z), 2.3f, 71f) - 0.5f) * Cell * 0.9f;
            z += (Noise(w, new Vector2(x, z), 2.3f, 73f) - 0.5f) * Cell * 0.9f;
        }
        var p = new Vector3(x, Sample(w.h, x, z), z);
        float tone = Fbm(w, new Vector2(x, z), 0.16f, 37f) * 2.4f - 0.7f;
        // A rim of pale stone along every drop, so where the ground ends reads at a glance.
        if (d > -0.3f && d < 0.55f && p.y > -0.8f && p.y < 0.2f && Sample(w.drop, x, z) > 0.5f) tone = 1.3f;
        var v = MakeVertex(p, NormalAt(w, x, z), Sample(w.rock, x, z), Shade(w, p, d), tone);
        ushort at = (ushort)mesh.vertices.Count;
        mesh.vertices.Add(v);
        index.Add(key, at);
        return at;
    }

    // ---- Rocks ---------------------------------------------------------------------

    struct Shape { public Vector3[] v; public int[] t; }

    // Thins a model out by merging the vertices that share a box of a coarse grid. Scaled to a width of 2.
    static Shape Thin(Mesh mesh, int boxes)
    {
        Vector3[] source = mesh.vertices;
        int[] triangles = mesh.triangles;
        Bounds b = mesh.bounds;
        float size = Mathf.Max(b.size.x, b.size.z);
        float box = size / boxes;

        var cells = new Dictionary<Vector3Int, int>();
        var sum = new List<Vector3>();
        var count = new List<int>();
        var map = new int[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            Vector3 p = source[i] - b.center;
            var key = new Vector3Int(Mathf.FloorToInt(p.x / box), Mathf.FloorToInt(p.y / box), Mathf.FloorToInt(p.z / box));
            if (!cells.TryGetValue(key, out int c))
            {
                c = sum.Count;
                cells.Add(key, c);
                sum.Add(Vector3.zero);
                count.Add(0);
            }
            map[i] = c;
            sum[c] += p;
            count[c]++;
        }

        var shape = new Shape { v = new Vector3[sum.Count] };
        for (int i = 0; i < sum.Count; i++) shape.v[i] = sum[i] / count[i] * (2f / size);
        var t = new List<int>();
        var seen = new HashSet<Vector3Int>();
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int a = map[triangles[i]], c = map[triangles[i + 1]], e = map[triangles[i + 2]];
            if (a == c || c == e || a == e) continue;
            int low = Mathf.Min(a, c, e), high = Mathf.Max(a, c, e);
            if (!seen.Add(new Vector3Int(low, a + c + e - low - high, high))) continue;
            t.Add(a); t.Add(c); t.Add(e);
        }
        shape.t = t.ToArray();
        return shape;
    }

    // Boulders, half buried, in clusters along the outline: they break up the edge. None reaches more than a few
    // tens of centimetres inside it.
    static void ScatterRocks(Work w, MeshData[] high, MeshData[] low, System.Random rng)
    {
        Mesh[] models = w.look.rocks;
        var fine = new Shape[models.Length];
        var coarse = new Shape[models.Length];
        for (int i = 0; i < models.Length; i++) { fine[i] = Thin(models[i], 6); coarse[i] = Thin(models[i], 3); }

        int segments = w.line.Length;
        float walked = 0f;
        for (int s = 0; s < segments; s++)
        {
            Vector2 a = w.line[s], b = w.line[(s + 1) % segments];
            walked += Vector2.Distance(a, b);
            if (walked < RockStep) continue;
            walked -= RockStep;

            Vector2 dir = (b - a).normalized;
            var outward = new Vector2(dir.y, -dir.x);
            LandEdge kind = w.kinds[s];
            bool open = w.land.openEdge[s];
            // Some stretches are bare cliff, others are piled with boulders.
            float crowd = Mathf.PerlinNoise(w.noise.x + s * 0.17f, w.noise.y + 9f);
            if (crowd < 0.38f) continue;

            int count = 1 + rng.Next(crowd > 0.55f ? 4 : 2);
            for (int n = 0; n < count; n++)
            {
                bool big = n == 0 && rng.NextDouble() < 0.3;
                float radius = big ? Range(rng, 0.9f, 1.8f) : Range(rng, 0.2f, 0.7f);
                float out_ = radius * 0.85f + Range(rng, -0.15f, n == 0 ? 0.5f : 2.2f);
                if (open) out_ = radius * 0.5f + Range(rng, -0.1f, n == 0 ? 0.3f : 2.6f);
                Vector2 p = Vector2.Lerp(a, b, Range(rng, 0f, 1f)) + outward * out_ + dir * Range(rng, -0.8f, 0.8f);
                AddRock(w, high, low, fine, coarse, rng, p, radius, n < 2);
            }
        }

        // Bigger ones farther out, on the mountain sides and in the canyons.
        for (int placed = 0, attempt = 0; placed < 45 && attempt < 2000; attempt++)
        {
            var p = new Vector2(Range(rng, -44f, 44f), Range(rng, -30f, 34f));
            float d = Sample(w.d, p.x, p.y);
            if (d < 3f || d > 14f) continue;
            placed++;
            AddRock(w, high, low, fine, coarse, rng, p, Range(rng, 0.6f, 1.6f), placed % 2 == 0);
        }
    }

    static void AddRock(Work w, MeshData[] high, MeshData[] low, Shape[] fine, Shape[] coarse, System.Random rng,
                        Vector2 p, float radius, bool alsoLow)
    {
        int model = rng.Next(fine.Length);
        var rot = Quaternion.Euler(Range(rng, -18f, 18f), Range(rng, 0f, 360f), Range(rng, -18f, 18f));
        var scale = new Vector3(radius, radius * Range(rng, 0.7f, 1.25f), radius);
        float d = Sample(w.d, p.x, p.y);
        float ground = Sample(w.h, p.x, p.y);
        // Out of sight deep under water; farther out only flat jagged tips would break the surface.
        if (ground < w.land.seaLevel - 1.5f || (ground < w.land.seaLevel && d > 2.5f)) return;
        var centre = new Vector3(p.x, ground, p.y);

        float tone = Range(rng, 0.1f, 1f);
        float shade = Shade(w, centre + Vector3.up * radius * 0.5f, Mathf.Max(d, 0.1f));
        float reach = Mathf.Max(0f, radius - d);      // how far it sticks out over the playable ground

        int chunksX = NX / Root / ChunkRootsX;
        int c = Mathf.Clamp((int)((p.y - Z0) / Cell) / (Root * ChunkRootsZ), 0, NZ / Root / ChunkRootsZ - 1) * chunksX
                + Mathf.Clamp((int)((p.x - X0) / Cell) / (Root * ChunkRootsX), 0, chunksX - 1);
        if (reach > 0.45f || BlocksEntrance(w, p, radius, false)) return;
        AddShape(high[c], fine[model], centre, rot, scale, shade, tone);
        if (alsoLow) AddShape(low[c], coarse[model], centre, rot, scale, shade, tone);
    }

    static void AddShape(MeshData mesh, Shape shape, Vector3 centre, Quaternion rot, Vector3 scale, float shade, float tone)
    {
        var v = new Vector3[shape.v.Length];
        var n = new Vector3[shape.v.Length];
        for (int i = 0; i < v.Length; i++) v[i] = rot * Vector3.Scale(shape.v[i], scale);
        for (int i = 0; i < shape.t.Length; i += 3)
        {
            int a = shape.t[i], b = shape.t[i + 1], c = shape.t[i + 2];
            Vector3 face = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            n[a] += face; n[b] += face; n[c] += face;
        }
        if (mesh.vertices.Count + v.Length > 65000) return;
        int first = mesh.vertices.Count;
        for (int i = 0; i < v.Length; i++)
        {
            // Darker towards the ground it sits in, which seats it.
            float contact = Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(v[i].y / scale.y + 0.4f));
            mesh.vertices.Add(MakeVertex(centre + v[i], n[i].normalized, 1f, shade * contact, tone));
        }
        foreach (int t in shape.t) mesh.indices.Add((ushort)(first + t));
    }

    // ---- Water and scrap -----------------------------------------------------------

    // A grid at sea level, twice as fine in the shallows, where the foam and the shore are.
    static MeshData BuildWater(Work w)
    {
        var mesh = new MeshData();
        var index = new Dictionary<int, ushort>();
        for (int j = 0; j + 4 <= NZ; j += 4)
            for (int i = 0; i + 4 <= NX; i += 4)
            {
                if (!Wet(w, i, j, 4, out bool shallow)) continue;
                if (!shallow) WaterQuad(w, mesh, index, i, j, 4);
                else
                    for (int n = 0; n < 4; n++)
                        if (Wet(w, i + n % 2 * 2, j + n / 2 * 2, 2, out _))
                            WaterQuad(w, mesh, index, i + n % 2 * 2, j + n / 2 * 2, 2);
            }
        return mesh;
    }

    // True if any of the square is under the sea.
    static bool Wet(Work w, int i, int j, int size, out bool shallow)
    {
        bool wet = false, sea = false;
        shallow = false;
        for (int z = 0; z <= size; z++)
            for (int x = 0; x <= size; x++)
            {
                int k = At(i + x, j + z);
                float depth = w.land.seaLevel - w.h[k];
                wet |= w.d[k] > 0f && depth > 0f;
                shallow |= depth < 0.8f;
                sea |= w.sea[k] > 0.15f;
            }
        return wet && sea;
    }

    static void WaterQuad(Work w, MeshData mesh, Dictionary<int, ushort> index, int i, int j, int size)
    {
        ushort a = Wave(w, mesh, index, i, j), b = Wave(w, mesh, index, i, j + size);
        ushort c = Wave(w, mesh, index, i + size, j + size), e = Wave(w, mesh, index, i + size, j);
        mesh.indices.Add(a); mesh.indices.Add(b); mesh.indices.Add(c);
        mesh.indices.Add(a); mesh.indices.Add(c); mesh.indices.Add(e);
    }

    static ushort Wave(Work w, MeshData mesh, Dictionary<int, ushort> index, int i, int j)
    {
        int key = At(i, j);
        if (index.TryGetValue(key, out ushort found)) return found;
        float depth = w.land.seaLevel - w.h[key];
        Vector2 p = Point(i, j);
        float foam = (1f - Smooth(0f, 0.5f, depth)) * (0.35f + 0.75f * Noise(w, p, 0.7f, 19f));
        ushort at = (ushort)mesh.vertices.Count;
        mesh.vertices.Add(MakeVertex(new Vector3(p.x, w.land.seaLevel, p.y), Vector3.up, depth / DeepWater, foam, 0f));
        index.Add(key, at);
        return at;
    }

    // Big scrap heaps along the scrap stretches of the outline, resting on the bank just past it.
    static LandPlacement[] PlaceScrap(Work w, System.Random rng)
    {
        var placed = new List<LandPlacement>();
        LandProp[] props = w.look.scrap;
        if (props == null || props.Length == 0) return placed.ToArray();

        float walked = ScrapStep * 0.5f;
        int segments = w.line.Length;
        for (int s = 0; s < segments && placed.Count < MaxScrap; s++)
        {
            Vector2 a = w.line[s], b = w.line[(s + 1) % segments];
            if (w.kinds[s] != LandEdge.Scrap) continue;
            walked += Vector2.Distance(a, b);
            if (walked < ScrapStep) continue;
            walked -= ScrapStep;

            int k = rng.Next(props.Length);
            LandProp prop = props[k];
            float scale = Range(rng, prop.scale.x, prop.scale.y);
            Bounds mesh = prop.mesh.bounds;
            float radius = Mathf.Min(mesh.extents.x, mesh.extents.z) * scale;
            Vector2 dir = (b - a).normalized;
            var outward = new Vector2(dir.y, -dir.x);
            Vector2 p = a + outward * (radius + Range(rng, 0.1f, 0.6f));
            // Long side along the edge, so it does not stick into the playable ground.
            float yaw = Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg + Range(rng, -40f, 40f) + (mesh.extents.x < mesh.extents.z ? 90f : 0f);
            var rot = Quaternion.Euler(Range(rng, -10f, 10f), yaw, Range(rng, -10f, 10f));
            Vector3 centre = rot * new Vector3(mesh.center.x * scale, 0f, mesh.center.z * scale);
            p += outward * Range(rng, 0f, 1.2f);
            for (int corner = 0; corner < 4; corner++)
            {
                // Moved out until no corner of it hangs over the playable ground.
                Vector3 c = rot * new Vector3((corner % 2 * 2 - 1) * mesh.extents.x, 0f, (corner / 2 * 2 - 1) * mesh.extents.z) * scale;
                for (int n = 0; n < 20 && Sample(w.d, p.x + c.x, p.y + c.z) < -0.2f; n++) p += outward * 0.25f;
            }
            float ground = Mathf.Min(Sample(w.h, p.x, p.y), Sample(w.h, p.x + outward.x, p.y + outward.y));
            if (BlocksEntrance(w, p, radius, true)) continue;
            placed.Add(new LandPlacement
            {
                prop = k,
                position = new Vector3(p.x - centre.x, ground - prop.sink * mesh.size.y * scale, p.y - centre.z),
                rotation = rot,
                scale = scale,
                detail = placed.Count % 2 == 1,
            });
        }
        return placed.ToArray();
    }

    // ---- Saving --------------------------------------------------------------------

    static void Save(Work w, MeshData[] high, MeshData[] low, MeshData water)
    {
        MapLand land = w.land;
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(land)))
            if (o is Mesh old) Object.DestroyImmediate(old, true);

        land.high = new Mesh[high.Length];
        land.low = new Mesh[low.Length];
        int trianglesHigh = 0, trianglesLow = 0;
        for (int i = 0; i < high.Length; i++)
        {
            land.high[i] = Store(land, high[i], "High" + i);
            land.low[i] = Store(land, low[i], "Low" + i);
            trianglesHigh += high[i].indices.Count / 3;
            trianglesLow += low[i].indices.Count / 3;
        }
        land.water = water.indices.Count > 0 ? Store(land, water, "Water") : null;
        EditorUtility.SetDirty(land);
        AssetDatabase.SaveAssetIfDirty(land);
        Debug.Log("LandBaker: " + land.name + " triangles HIGH " + trianglesHigh + ", LOW " + trianglesLow + ", water "
                  + water.indices.Count / 3 + ", scrap heaps " + land.scrap.Length);
    }

    static Mesh Store(MapLand land, MeshData data, string name)
    {
        var mesh = new Mesh { name = name };
        mesh.SetVertexBufferParams(data.vertices.Count,
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4));
        mesh.SetVertexBufferData(data.vertices, 0, 0, data.vertices.Count);
        mesh.SetIndexBufferParams(data.indices.Count, IndexFormat.UInt16);
        mesh.SetIndexBufferData(data.indices, 0, 0, data.indices.Count);
        mesh.subMeshCount = 1;
        mesh.SetSubMesh(0, new SubMeshDescriptor(0, data.indices.Count));
        mesh.RecalculateBounds();
        AssetDatabase.AddObjectToAsset(mesh, land);
        // Nothing reads it at run time, so no CPU copy is kept.
        var so = new SerializedObject(mesh);
        so.FindProperty("m_IsReadable").boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();
        return mesh;
    }

    // The land materials take their textures from the planet's ground and wall materials, so there is one place to
    // change them.
    static void SetUpMaterials(PlanetDef planet)
    {
        PlanetLandscape look = planet.landscape;
        foreach (Material m in new[] { look.land, look.landLow })
        {
            m.SetTexture("_SandMap", planet.groundMaterial.GetTexture("_BaseMap"));
            m.SetTexture("_SandNormal", planet.groundMaterial.GetTexture("_BumpMap"));
            m.SetFloat("_SandTile", planet.groundTileSize);
            m.SetTexture("_RockMap", planet.wallMaterial.GetTexture("_BaseMap"));
            m.SetTexture("_RockNormal", planet.wallMaterial.GetTexture("_BumpMap"));
            m.SetFloat("_RockTile", look.rockTileSize);
            m.SetColor("_RockColor", look.rockTint);
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssetIfDirty(m);
        }
    }

    // ---- Noise ---------------------------------------------------------------------

    static float Noise(Work w, Vector2 p, float frequency, float offset) =>
        Mathf.Clamp01(Mathf.PerlinNoise(w.noise.x + offset + p.x * frequency, w.noise.y + offset * 0.71f + p.y * frequency));

    static float Fbm(Work w, Vector2 p, float frequency, float offset) =>
        Noise(w, p, frequency, offset) * 0.6f + Noise(w, p, frequency * 2.3f, offset + 17f) * 0.28f +
        Noise(w, p, frequency * 5.1f, offset + 29f) * 0.12f;

    // Noise with sharp crests (0..1).
    static float Ridged(Work w, Vector2 p, float frequency, float offset)
    {
        float a = 1f - Mathf.Abs(Noise(w, p, frequency, offset) * 2f - 1f);
        float b = 1f - Mathf.Abs(Noise(w, p, frequency * 2.4f, offset + 7f) * 2f - 1f);
        float c = 1f - Mathf.Abs(Noise(w, p, frequency * 5.5f, offset + 13f) * 2f - 1f);
        return Mathf.Clamp01((a * a + 0.35f * b * b * a + 0.12f * c * c * a) / 1.3f * 1.4f - 0.15f);
    }

    static float Smooth(float from, float to, float value)
    {
        float t = Mathf.Clamp01((value - from) / (to - from));
        return t * t * (3f - 2f * t);
    }

    static float Range(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);
}

// Inspector and Scene view handles for a level's outline: drag the dots, then press Bake.
[CustomEditor(typeof(MapLand))]
class MapLandEditor : Editor
{
    static readonly Color[] Colors = { Color.red, Color.yellow, Color.cyan, Color.gray };   // per LandEdge

    void OnEnable() => SceneView.duringSceneGui += Draw;
    void OnDisable() => SceneView.duringSceneGui -= Draw;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.HelpBox("Scene view: drag the dots (red mountain, yellow canyon, blue sea, grey scrap), " +
                                "then Bake. The thin white line is the baked barrier.", MessageType.Info);
        if (GUILayout.Button("Bake")) LandBaker.Bake((MapLand)target);
    }

    void Draw(SceneView view)
    {
        var land = (MapLand)target;
        if (land.points == null) return;
        for (int i = 0; i < land.points.Length; i++)
        {
            LandPoint p = land.points[i];
            var at = new Vector3(p.position.x, 0.1f, p.position.y);
            Vector2 next = land.points[(i + 1) % land.points.Length].position;
            Handles.color = Colors[(int)p.edge];
            Handles.DrawAAPolyLine(4f, at, new Vector3(next.x, 0.1f, next.y));
            Handles.Label(at, i + " " + p.edge + " " + p.height);
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.FreeMoveHandle(at, 0.5f, Vector3.zero, Handles.SphereHandleCap);
            if (!EditorGUI.EndChangeCheck()) continue;
            Undo.RecordObject(land, "Move outline point");
            land.points[i].position = new Vector2(moved.x, moved.z);
            EditorUtility.SetDirty(land);
        }
        if (land.entrances != null)
            for (int i = 0; i < land.entrances.Length; i++)
            {
                LandEntrance e = land.entrances[i];
                var at = new Vector3(e.position.x, 0.1f, e.position.y);
                Handles.color = Color.green;
                Handles.ArrowHandleCap(0, at, Quaternion.Euler(0f, e.heading, 0f), 3f, EventType.Repaint);
                Handles.Label(at, e.kind.ToString());
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.FreeMoveHandle(at, 0.6f, Vector3.zero, Handles.CubeHandleCap);
                if (!EditorGUI.EndChangeCheck()) continue;
                Undo.RecordObject(land, "Move entrance");
                land.entrances[i].position = new Vector2(moved.x, moved.z);
                EditorUtility.SetDirty(land);
            }
        if (land.outline == null) return;
        Handles.color = Color.white;
        for (int i = 0; i < land.outline.Length; i++)
        {
            Vector2 a = land.outline[i], b = land.outline[(i + 1) % land.outline.Length];
            Handles.DrawLine(new Vector3(a.x, 0.1f, a.y), new Vector3(b.x, 0.1f, b.y));
        }
    }
}

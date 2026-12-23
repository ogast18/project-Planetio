using UnityEngine;

/// <summary>
/// Draws the repair zone around the base (its Repair Range): a soft green glow in the middle, an empty band,
/// a bright ring at the edge that fades upward like a wall, and green crosses popping up inside.
/// Put it on the Base object, next to PlayerBase. It only shows while repairs are possible: during the break
/// between waves (untick Only During Break to show it all the time).
/// </summary>
[RequireComponent(typeof(PlayerBase))]
public class RepairZoneDisplay : MonoBehaviour
{
    [Tooltip("Fallback only, used when Resources/GroundFx is missing. The look comes from vertex colours of GroundFx")]
    [SerializeField] Material zoneMaterial;
    [SerializeField] float groundHeight = 0.04f;
    [Tooltip("Show the zone only during the break between waves, when the base repairs")]
    [SerializeField] bool onlyDuringBreak = true;
    [SerializeField, Range(16, 128)] int segments = 64;
    [Tooltip("Height of the fading wall at the edge of the zone, in metres")]
    [SerializeField] float wallHeight = 0.8f;
    [SerializeField] Color zoneColor = new Color(0.3f, 1f, 0.45f, 1f);

    [Tooltip("Stripe colour of the zone once the area is clear and the vehicle must drive back here to finish (alpha ignored)")]
    [SerializeField] Color returnColor = new Color(0.91f, 0.71f, 0.42f, 1f);   // UI amber #E8B46A
    [Tooltip("Size of one stripe pair in metres, the same at any zone radius")]
    [SerializeField] float stripeSize = 6f;
    [Tooltip("How fast the stripes travel up the wall, in texture repeats per second")]
    [SerializeField] float stripeSpeed = 0.2f;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

    // Floor profile, from the centre to the edge: green in the middle, empty in between, bright ring at the edge.
    static readonly float[] RingRadius = { 0.35f, 0.7f, 0.9f, 1f };
    static readonly float[] RingAlpha = { 0.22f, 0f, 0.3f, 0.9f };
    const float CenterAlpha = 0.45f;
    const float WallAlpha = 0.6f;

    PlayerBase playerBase;
    GameObject zone;
    MeshRenderer zoneRenderer;
    MeshFilter zoneFilter;
    Material greenMat;
    Mesh mesh;
    MaterialPropertyBlock block;
    bool greenSet;

    // Return mode: construction-site stripes on their own mesh and material, swapped in only when the mode changes.
    Mesh returnMesh;
    Vector2[] returnBaseUV;   // u around 0..1, v up 0..1, before tiling
    Vector2[] returnUV;       // tiled and scrolled copy written to the mesh
    Texture2D stripeTex;
    Material stripeMat;
    bool returnSet;
    float stripeOffsetY;

    // Crosses
    ParticleSystem crosses;
    Texture2D crossTex;
    Material crossMat;
    float crossRange = -1f;
    bool crossesOn;

    // The level is clear (or a retreat started) and the vehicle must drive back: the amber stripes and the base's siren.
    public static bool ReturnZoneOn => GameManager.ReturnOpen && GameManager.Instance != null
                                       && GameManager.Instance.Current == GameManager.State.Playing;

    void Awake()
    {
        playerBase = GetComponent<PlayerBase>();

        Material fx = Resources.Load<Material>("GroundFx");
        Material mat = fx != null ? fx : zoneMaterial;
        if (mat == null)
        {
            Debug.LogWarning("RepairZoneDisplay found no GroundFx material and has no Zone Material, so no green zone is drawn.", this);
            enabled = false;
            return;
        }
        block = new MaterialPropertyBlock();
        Build(mat);
        if (fx != null)
        {
            BuildCrosses(fx);
            BuildReturn(fx);
        }
    }

    // One mesh of radius 1 (scaled to the repair range every frame): the floor rings and the wall at the edge.
    void Build(Material mat)
    {
        int s = segments;
        int ringCount = RingRadius.Length;
        int wallBase = 1 + ringCount * s;
        var verts = new Vector3[wallBase + 2 * s];
        var cols = new Color[verts.Length];
        var uvs = new Vector2[verts.Length];
        var tris = new int[s * (1 + 2 * (ringCount - 1) + 4) * 3];   // per segment: fan + ring bands + wall (2 sides x 2 triangles)
        int t = 0;

        verts[0] = Vector3.zero;
        cols[0] = new Color(1f, 1f, 1f, CenterAlpha);
        for (int i = 0; i < s; i++)
        {
            float a = i / (float)s * Mathf.PI * 2f;
            float sin = Mathf.Sin(a), cos = Mathf.Cos(a);
            for (int r = 0; r < ringCount; r++)
            {
                int v = 1 + r * s + i;
                verts[v] = new Vector3(sin * RingRadius[r], 0f, cos * RingRadius[r]);
                cols[v] = new Color(1f, 1f, 1f, RingAlpha[r]);
            }
            verts[wallBase + i] = new Vector3(sin, 0f, cos);
            cols[wallBase + i] = new Color(1f, 1f, 1f, WallAlpha);
            verts[wallBase + s + i] = new Vector3(sin, wallHeight, cos);
            cols[wallBase + s + i] = new Color(1f, 1f, 1f, 0f);
        }
        // GroundFx's texture is a soft dot: sample its solid centre (same trick as MudLake).
        for (int i = 0; i < uvs.Length; i++) uvs[i] = new Vector2(0.5f, 0.5f);

        for (int i = 0; i < s; i++)
        {
            int n = (i + 1) % s;
            // Centre fan.
            tris[t++] = 0; tris[t++] = 1 + i; tris[t++] = 1 + n;
            // Bands between neighbouring rings.
            for (int r = 0; r < ringCount - 1; r++)
            {
                int ai = 1 + r * s + i, an = 1 + r * s + n, bi = 1 + (r + 1) * s + i, bn = 1 + (r + 1) * s + n;
                tris[t++] = ai; tris[t++] = bi; tris[t++] = bn;
                tris[t++] = ai; tris[t++] = bn; tris[t++] = an;
            }
            // Wall, both sides, because GroundFx may cull back faces.
            int lo = wallBase + i, ln = wallBase + n, hi = wallBase + s + i, hn = wallBase + s + n;
            tris[t++] = lo; tris[t++] = hi; tris[t++] = hn;
            tris[t++] = lo; tris[t++] = hn; tris[t++] = ln;
            tris[t++] = lo; tris[t++] = hn; tris[t++] = hi;
            tris[t++] = lo; tris[t++] = ln; tris[t++] = hn;
        }

        mesh = new Mesh { name = "RepairZone" };
        mesh.vertices = verts;
        mesh.colors = cols;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateBounds();

        zone = new GameObject("RepairZone");
        greenMat = mat;
        zoneFilter = zone.AddComponent<MeshFilter>();
        zoneFilter.sharedMesh = mesh;
        var mr = zoneRenderer = zone.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        zone.SetActive(false);
    }

    // Hazard-stripe look for the return mode: a striped floor ring plus a wall that fades upward, with real UVs.
    // Both are built once; the texture scrolls on the material, so the mesh never changes.
    void BuildReturn(Material fx)
    {
        int s = segments;
        int cols = s + 1;   // one extra column so the texture does not run backwards over the seam
        const float innerR = 0.82f, floorAlpha = 0.9f, floorV = 0.15f;
        var verts = new Vector3[4 * cols];   // floor inner, floor outer, wall bottom, wall top
        var colors = new Color[verts.Length];
        var uvs = new Vector2[verts.Length];
        var tris = new int[s * 6 * 3];
        for (int i = 0; i < cols; i++)
        {
            float u = i / (float)s;
            float a = u * Mathf.PI * 2f;
            float sin = Mathf.Sin(a), cos = Mathf.Cos(a);
            verts[i] = new Vector3(sin * innerR, 0f, cos * innerR);
            verts[cols + i] = new Vector3(sin, 0f, cos);
            verts[2 * cols + i] = new Vector3(sin, 0f, cos);
            verts[3 * cols + i] = new Vector3(sin, wallHeight, cos);
            colors[i] = colors[cols + i] = colors[2 * cols + i] = new Color(1f, 1f, 1f, floorAlpha);
            colors[3 * cols + i] = new Color(1f, 1f, 1f, 0f);
            uvs[i] = new Vector2(u, 0f);
            uvs[cols + i] = new Vector2(u, floorV);
            uvs[2 * cols + i] = new Vector2(u, 0f);
            uvs[3 * cols + i] = new Vector2(u, 1f);
        }
        int t = 0;
        for (int i = 0; i < s; i++)
        {
            int n = i + 1;
            int ai = i, an = n, bi = cols + i, bn = cols + n;
            tris[t++] = ai; tris[t++] = bi; tris[t++] = bn;
            tris[t++] = ai; tris[t++] = bn; tris[t++] = an;
            // Wall, both sides, because GroundFx may cull back faces.
            int lo = 2 * cols + i, ln = 2 * cols + n, hi = 3 * cols + i, hn = 3 * cols + n;
            tris[t++] = lo; tris[t++] = hi; tris[t++] = hn;
            tris[t++] = lo; tris[t++] = hn; tris[t++] = ln;
            tris[t++] = lo; tris[t++] = hn; tris[t++] = hi;
            tris[t++] = lo; tris[t++] = ln; tris[t++] = hn;
        }
        returnMesh = new Mesh { name = "RepairZoneReturn" };
        returnMesh.vertices = verts;
        returnMesh.colors = colors;
        returnMesh.uv = uvs;
        returnMesh.MarkDynamic();   // its UVs scroll every frame
        returnBaseUV = uvs;
        returnUV = new Vector2[uvs.Length];
        returnMesh.triangles = tris;
        returnMesh.RecalculateBounds();

        // Neon diagonal stripes (45 degrees): the pattern depends on (x + y) only and repeats every 32 px, so it tiles
        // without a seam. Bright amber bands with soft glowing edges over a clear gap: drawn additive, so no black.
        const int size = 64;
        Color32 amber = returnColor;
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = (x + y) % 32 + 0.5f;
                // Band is 20 of 32 px wide. edge = px inside the band (+) or to the nearest band, across the wrap (-).
                float edge = d < 20f ? Mathf.Min(d, 20f - d) : -Mathf.Min(d - 20f, 32f - d);
                float a = edge >= 0f ? Mathf.Clamp01(edge / 2.5f)        // solid core, 2.5 px soft edge
                                     : 0.35f * Mathf.Exp(edge / 2f);     // faint glow bleeding into the gap
                amber.a = (byte)(255f * Mathf.Max(a, 0.06f));            // the gap keeps a faint neon haze
                px[y * size + x] = amber;
            }
        stripeTex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "RepairStripes", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        stripeTex.SetPixels32(px);
        stripeTex.Apply(true, true);   // build mipmaps, keep no CPU copy

        Material glow = Resources.Load<Material>("VfxParticle");   // additive: the stripes glow like neon
        stripeMat = new Material(glow != null ? glow : fx) { name = "RepairStripes" };
        stripeMat.SetTexture(BaseMapId, stripeTex);
        stripeMat.SetColor(BaseColorId, Color.white);
    }

    // Green plus-signs that pop up at random points inside the zone, float up a little and fade.
    void BuildCrosses(Material fx)
    {
        const int size = 64;
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Abs(x - 31.5f), dy = Mathf.Abs(y - 31.5f);
                float h = Mathf.Clamp01(8f - dy) * Mathf.Clamp01(28f - dx);   // horizontal arm, 16 px thick, 1 px soft edge
                float v = Mathf.Clamp01(8f - dx) * Mathf.Clamp01(28f - dy);   // vertical arm
                px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Max(h, v) * 255f));
            }
        crossTex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "RepairCross", wrapMode = TextureWrapMode.Clamp };
        crossTex.SetPixels32(px);
        crossTex.Apply(false, true);   // keep no CPU copy

        crossMat = new Material(fx) { name = "RepairCross" };
        crossMat.SetTexture(BaseMapId, crossTex);

        var go = new GameObject("RepairCrosses");
        go.transform.SetParent(zone.transform, false);
        crosses = go.AddComponent<ParticleSystem>();
        crosses.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = crosses.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Local;   // ignore the zone's (range,1,range) scale
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = 1.2f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 0.9f);
        main.startColor = new Color(0.35f, 1f, 0.45f, 1f);
        main.maxParticles = 16;

        var emission = crosses.emission;
        emission.rateOverTime = 6f;
        emission.enabled = false;

        var shape = crosses.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radiusThickness = 1f;                       // fill the whole disc, not only the rim
        shape.rotation = new Vector3(90f, 0f, 0f);        // lie on the ground

        var vel = crosses.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = 0f; vel.y = 0.6f; vel.z = 0f;

        var col = crosses.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.sharedMaterial = crossMat;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
    }

    void LateUpdate()
    {
        if (zone == null) return;

        float range = playerBase.Current.repairRange;
        bool repairs = playerBase.stats != null && range > 0f && playerBase.Current.vehicleRepairPercentPerSecond > 0f;
        bool inBreak = WaveManager.Instance != null && WaveManager.Instance.IsBreak;
        bool playing = GameManager.Instance == null || GameManager.Instance.Current == GameManager.State.Playing;
        bool returning = ReturnZoneOn;
        // Once the round has ended (e.g. a retreat during the break) nothing shows, or the green zone would come back.
        bool show = playing && (returning || (repairs && (!onlyDuringBreak || inBreak)));

        // Once the level is clear the same zone shows where to drive back to: construction-site stripes.
        bool stripes = returning && stripeMat != null;
        if (returning) range = GameManager.Instance.ReturnRadius;
        if (stripes != returnSet)
        {
            // Swap mesh and material only when the mode changes.
            returnSet = stripes;
            zoneFilter.sharedMesh = stripes ? returnMesh : mesh;
            zoneRenderer.sharedMaterial = stripes ? stripeMat : greenMat;
            if (stripes) zoneRenderer.SetPropertyBlock(null);   // the block's green tint must not touch the stripes
            greenSet = false;
        }
        if (!stripes && !greenSet)
        {
            block.SetColor(BaseColorId, zoneColor);
            zoneRenderer.SetPropertyBlock(block);
            greenSet = true;
        }

        if (zone.activeSelf != show) zone.SetActive(show);
        if (!show) return;

        Vector3 p = transform.position;
        p.y = groundHeight;
        zone.transform.position = p;
        zone.transform.localScale = new Vector3(range, 1f, range);

        if (stripes)
        {
            // URP particle shaders ignore the material's tiling and offset, so both are baked into the mesh UVs.
            // Stripes keep a fixed size in metres: a whole number of repeats around the circle (no seam), scrolled up.
            float around = Mathf.Max(1f, Mathf.Round(2f * Mathf.PI * range / stripeSize));
            float up = wallHeight / stripeSize;
            stripeOffsetY = Mathf.Repeat(stripeOffsetY - stripeSpeed * Time.deltaTime, 1f);
            for (int i = 0; i < returnUV.Length; i++)
                returnUV[i] = new Vector2(returnBaseUV[i].x * around, returnBaseUV[i].y * up + stripeOffsetY);
            returnMesh.uv = returnUV;
        }

        if (crosses == null) return;

        // Crosses only in the green repair mode.
        bool wantCrosses = !returning;
        if (wantCrosses != crossesOn)
        {
            var em = crosses.emission;
            em.enabled = wantCrosses;
            crossesOn = wantCrosses;
        }
        if (wantCrosses && !Mathf.Approximately(range, crossRange))
        {
            var sh = crosses.shape;
            sh.radius = range;
            crossRange = range;
        }
    }

    void OnDestroy()
    {
        if (zone != null) Destroy(zone);
        if (mesh != null) Destroy(mesh);
        if (returnMesh != null) Destroy(returnMesh);
        if (stripeMat != null) Destroy(stripeMat);
        if (stripeTex != null) Destroy(stripeTex);
        if (crossMat != null) Destroy(crossMat);
        if (crossTex != null) Destroy(crossTex);
    }
}

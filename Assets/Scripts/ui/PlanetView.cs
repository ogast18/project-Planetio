using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// The live 3D part of the PLANETS page: the planets as spheres in space, filmed by its own camera that fills a rectangle
// of the menu UI. Put it on the same object as MainMenu and drag in the material below (MainMenu adds it by itself if missing).
// Overview: all planets side by side, turning slowly. Tap a planet and the camera glides to it, the planet turns its
// front to the camera and its levels appear as holographic bullets on the ground, joined into a route:
// check = completed, chevrons with a turning ring and a radar pulse = the current one, dim padlock = locked.
// A continuous line with light running along it leads into a completed level, flowing dashes into the current one,
// none further on.
// Tap a bullet to select that level. The stage is switched off whole (no rendering, no scripts) when the page is not shown.
// Look: a planet with baked maps (PlanetBaker) is a globe seen from orbit, lit by one sun, with drifting clouds and dust
// on a second, slightly larger sphere and a thin atmosphere. One without is a sphere wearing its ground material with a
// glow of its colour. Both in front of a field of stars; mesh, glow and stars are made in code.
// The zoom state and the selected level live here, so they survive the page being rebuilt (CLAIM, Settings, ...).
public class PlanetView : MonoBehaviour
{
    [Header("Assets")]
    [SerializeField, Tooltip("A URP Lit material (e.g. MapBase). It is only tinted per object, never changed. Give it a texture and the spin becomes visible")] Material planetMaterial;

    [Header("Stage")]
    [SerializeField, Tooltip("Far from the menu camera and from the hangar stage")] Vector3 stagePosition = new Vector3(-500f, 0f, 0f);
    [SerializeField] Color backgroundColor = new Color(0.03f, 0.04f, 0.08f);

    [Header("Planets")]
    [SerializeField] float planetRadius = 2f;
    [SerializeField, Tooltip("Distance between two planet centres in the overview")] float planetSpacing = 7f;
    [SerializeField, Tooltip("Degrees per second a planet turns in the overview")] float spinSpeed = 6f;
    [SerializeField, Tooltip("How many times the ground texture repeats around (x) and pole to pole (y)")] Vector2 surfaceTiling = new Vector2(3f, 1.5f);
    [SerializeField, Range(1.2f, 3f), Tooltip("How far the atmosphere's glow reaches, as a multiple of the planet's size")] float atmosphereScale = 1.8f;
    [SerializeField, Range(0f, 1f)] float atmosphereStrength = 0.9f;
    [SerializeField, Range(1.05f, 1.8f), Tooltip("The same for a planet with baked maps: its air is thin")] float thinAtmosphereScale = 1.25f;
    [SerializeField, Tooltip("World direction towards the sun of the baked planets (the camera looks along +Z): from the upper left, in front")] Vector3 sunDirection = new Vector3(-0.38f, 0.42f, -0.82f);
    [SerializeField, Tooltip("Degrees per second a planet turns its front to the camera when zoomed")] float faceSpeed = 180f;

    [Header("Stars")]
    [SerializeField] int starCount = 350;
    [SerializeField, Tooltip("Width and height of the star field, in world units")] Vector2 starFieldSize = new Vector2(150f, 75f);
    [SerializeField, Tooltip("How far behind the planets the stars are")] float starDistance = 40f;
    [SerializeField] Vector2 starSizeRange = new Vector2(0.2f, 0.7f);

    [Header("Level markers")]
    [SerializeField, Tooltip("Diameter of a level bullet, in world units")] float bulletSize = 0.55f;
    [SerializeField, Tooltip("Tap radius around a marker, in world units (bigger than the marker so a finger can hit it)")] float touchRadius = 0.5f;
    [SerializeField, Tooltip("Width of the line between two levels, in world units, soft edges included")] float lineWidth = 0.17f;
    [SerializeField] float selectedScale = 1.5f;
    [SerializeField, Tooltip("Speed of the current level's radar pulse (radians per second, one wave per turn)")] float pulseSpeed = 4f;
    [SerializeField] Color lockedTint = new Color(0.62f, 0.68f, 0.76f);
    [SerializeField] Color currentTone = new Color(0.3f, 0.84f, 1f);
    [SerializeField] Color completedTone = new Color(0.36f, 0.95f, 0.66f);

    [Header("Camera")]
    [SerializeField, Range(20f, 80f)] float fieldOfView = 40f;
    [SerializeField, Tooltip("Distance in the overview")] float overviewDistance = 12f;
    [SerializeField, Tooltip("Distance when a planet is zoomed")] float zoomDistance = 7f;
    [SerializeField, Range(0f, 0.5f), Tooltip("Where the zoomed planet sits across the view (0 = left edge, 0.5 = centre). The side panel covers the right")] float planetScreenX = 0.3f;
    [SerializeField, Tooltip("Smaller = faster glide. About 4x this is the time the move takes")] float glideTime = 0.25f;

    // The planet the camera is zoomed on (-1 = overview) and the level picked on it (-1 = none yet). Set by taps, and by MainMenu.
    public int Focus { get; set; } = -1;
    public int SelectedLevel { get; set; } = -1;
    // Called after a tap changed Focus or SelectedLevel; MainMenu rebuilds its page.
    public System.Action Changed;

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    static readonly int NormalMap = Shader.PropertyToID("_NormalMap");
    static readonly int SunDir = Shader.PropertyToID("_SunDir");
    static readonly int Drift = Shader.PropertyToID("_Drift");
    static readonly Color SelectedTone = new Color(0.93f, 0.97f, 1f);

    const float MarkerLift = 0.07f, LineLift = 0.06f;   // above the surface, so no layer sinks into the planet
    const float LineArch = 0.07f;                       // the middle of a line rises this much more, so it reads as 3D
    const float FlowPeriod = 0.6f, DashPeriod = 0.18f;   // length of one repeat of the two line textures, in world units
    const float FlowSpeed = 0.9f, DashSpeed = 0.8f;     // repeats per second
    const int LinePoints = 24;                          // enough for a smooth arc between two levels
    const int Meridians = 96, Parallels = 48;           // enough that the planet's outline looks round
    const float AirHeight = 1.012f;                     // cloud sphere over the globe: below the lines and bullets

    // The route runs from RouteAngle degrees left of the planet's middle to as many degrees right; bullets sit
    // RouteZigzag degrees below and above the middle in turn. PlanetBaker paints each level's land there.
    const float RouteAngle = 32f, RouteZigzag = 14f;

    // Layers of a bullet, and the order everything see-through is drawn in.
    const float PlateSize = 1.3f, RingSize = 1.55f;     // quads relative to the bullet's diameter (room for shadow and arcs)
    const int LineOrder = 1, PlateOrder = 2, PulseOrder = 3, RingOrder = 4, IconOrder = 5;

    enum LevelState { Locked, Current, Done }

    struct Bullet
    {
        public Transform root, turn;   // root carries the collider and the size; turn is the segmented ring
        public Renderer plate, ring, icon;
    }

    GameObject stage;
    Camera cam;
    Transform camTransform;
    bool buildFailed, shown, snap;

    PlanetDef[] planets;
    Transform[] roots, bodies, markerRoots, halos;
    Bullet[][] markers;
    LineRenderer[][] lines;        // lines[p][i] joins level i and i + 1
    LevelState[][] states;
    Material plateArt, ringArt, checkArt, chevronArt, lockArt, pulseArt, flowLine, dashedLine, airArt, thinAirArt;
    Material[] globes, clouds;     // per planet; null without a baked map
    float[] haloScales;
    int globeGraphics = -1;        // the graphics level the globes are set up for
    Mesh quad, sphere;
    Renderer pulseRing;            // only one: there is only ever one current level on the focused planet
    int current = -1;              // that level on the focused planet (-1 = all completed)
    int styledSelected;            // the selection the rings are coloured for (MainMenu may set it after Show)
    float[] spin;
    MaterialPropertyBlock block;   // made in Build: Unity forbids creating it in a field initializer
    readonly System.Collections.Generic.List<Object> owned = new System.Collections.Generic.List<Object>();   // runtime materials, textures and meshes

    RectTransform viewArea;
    readonly Vector3[] corners = new Vector3[4];
    Rect lastRect;
    Vector3 camVelocity;

    // Catches taps on the 3D area. Raycasting happens only here, on a tap.
    sealed class TapCatcher : MonoBehaviour, IPointerClickHandler
    {
        public PlanetView view;
        public void OnPointerClick(PointerEventData e) { view.OnTap(e.position); }
    }

    // ---- API (called by MainMenu, on clicks only) ----------------------------------

    // Switches the stage on, fills the given UI rectangle with the camera and updates the bullets and lines.
    // The area gets an invisible child that catches taps; build the UI that must stay clickable AFTER it, so it is drawn on top.
    public void Show(RectTransform area, PlanetDef[] list)
    {
        if (!Build(list)) return;

        viewArea = area;
        var go = new GameObject("Tap", typeof(RectTransform), typeof(Image), typeof(TapCatcher));
        go.transform.SetParent(area, false);
        UIKit.Anchor((RectTransform)go.transform, 0f, 0f, 1f, 1f);
        go.GetComponent<Image>().color = Color.clear;   // raycastTarget stays on: that is what makes it catch the tap
        go.GetComponent<TapCatcher>().view = this;

        if (!shown) { shown = true; snap = true; stage.SetActive(true); }

        current = -1;
        for (int p = 0; p < planets.Length; p++)
        {
            markerRoots[p].gameObject.SetActive(p == Focus);
            if (p != Focus) continue;
            PlanetDef def = planets[p];
            for (int l = 0; l < markers[p].Length; l++)
            {
                LevelState state = Inventory.IsCompleted(def.levels[l]) ? LevelState.Done
                                 : Campaign.IsUnlocked(def, l) ? LevelState.Current : LevelState.Locked;
                states[p][l] = state;
                if (state == LevelState.Current) current = l;

                Color tone = ToneOf(state);
                Bullet b = markers[p][l];
                b.icon.sharedMaterial = state == LevelState.Done ? checkArt : state == LevelState.Current ? chevronArt : lockArt;
                Tint(b.plate, tone);
                Tint(b.icon, state == LevelState.Locked ? new Color(tone.r, tone.g, tone.b, 0.75f) : Color.Lerp(tone, Color.white, state == LevelState.Current ? 0.65f : 0.35f));

                if (l > 0)
                {
                    LineRenderer line = lines[p][l - 1];
                    line.enabled = state == LevelState.Done || states[p][l - 1] == LevelState.Done;
                    bool flows = state == LevelState.Done;
                    line.sharedMaterial = flows ? flowLine : dashedLine;
                    line.textureScale = new Vector2(1f / (flows ? FlowPeriod : DashPeriod), 1f);   // the shader repeats along this
                }
            }
        }
        StyleRings();
        pulseRing.enabled = current >= 0;
    }

    Color ToneOf(LevelState state) =>
        state == LevelState.Done ? completedTone : state == LevelState.Current ? currentTone : lockedTint;

    // The segmented ring: light on the selected level, in colour on the current one, faint on completed ones, none on locked.
    void StyleRings()
    {
        styledSelected = SelectedLevel;
        if (Focus < 0) return;
        for (int l = 0; l < markers[Focus].Length; l++)
        {
            LevelState state = states[Focus][l];
            bool selected = l == SelectedLevel;
            Renderer ring = markers[Focus][l].ring;
            ring.enabled = selected || state != LevelState.Locked;
            Color c = selected ? SelectedTone : ToneOf(state);
            if (!selected && state == LevelState.Done) c.a = 0.4f;
            Tint(ring, c);
        }
    }

    // Switches the whole stage and its camera off.
    public void Hide()
    {
        shown = false;
        viewArea = null;
        if (stage != null) stage.SetActive(false);
    }

    // ---- Stage -----------------------------------------------------------------------

    bool Build(PlanetDef[] list)
    {
        if (stage != null) return true;
        if (buildFailed) return false;
        if (list == null || list.Length == 0) { buildFailed = true; return false; }

        planets = list;
        Material mat = FindMaterial(list);
        Material glow = Resources.Load<Material>("VfxParticle");   // additive, soft round texture
        block = new MaterialPropertyBlock();

        stage = new GameObject("PlanetStage");
        stage.SetActive(false);   // nothing renders until Show
        stage.transform.position = stagePosition;

        BuildArt();
        if (glow != null)
        {
            airArt = NewArt(glow, 256, 256, false, q => AirTexel(q, atmosphereScale, Vector2.zero));
            if (System.Array.Exists(list, p => p.orbit.hasMap))
            {
                Vector2 towardsSun = ((Vector2)sunDirection).normalized;
                thinAirArt = NewArt(glow, 256, 256, false, q => AirTexel(q, thinAtmosphereScale, towardsSun));
            }
        }
        sphere = NewSphereMesh();
        pulseRing = NewQuad("Pulse", stage.transform, pulseArt, PulseOrder);
        pulseRing.enabled = false;

        int n = list.Length;
        roots = new Transform[n]; bodies = new Transform[n]; markerRoots = new Transform[n]; halos = new Transform[n];
        markers = new Bullet[n][]; lines = new LineRenderer[n][]; states = new LevelState[n][]; spin = new float[n];
        globes = new Material[n]; clouds = new Material[n]; haloScales = new float[n];
        for (int p = 0; p < n; p++)
        {
            roots[p] = new GameObject("Planet" + p).transform;
            roots[p].SetParent(stage.transform, false);
            roots[p].localPosition = new Vector3((p - (n - 1) * 0.5f) * planetSpacing, 0f, 0f);

            // The body is scaled, so the markers are not its children (they would be squashed with it).
            PlanetOrbit orbit = list[p].orbit;
            globes[p] = NewGlobe(list[p]);
            Material surface = globes[p] != null ? globes[p] : list[p].groundMaterial;
            if (surface != null && globes[p] == null)
            {
                surface = new Material(surface) { mainTextureScale = surfaceTiling };
                owned.Add(surface);
            }
            Renderer body = NewSphere("Body", roots[p], surface != null ? surface : mat, surface != null ? Color.white : list[p].color);
            body.transform.localScale = Vector3.one * (planetRadius * 2f);
            bodies[p] = body.transform;
            if (globes[p] != null) clouds[p] = NewClouds(list[p], body.transform);

            // The atmosphere: a see-through quad in front of the planet, placed against the camera every frame (PlaceHalos).
            Material halo = globes[p] != null ? thinAirArt : airArt;
            haloScales[p] = globes[p] != null ? thinAtmosphereScale : atmosphereScale;
            if (halo != null)
            {
                Renderer ring = NewQuad("Atmosphere" + p, stage.transform, halo, 0);   // under the lines and bullets
                Color c = globes[p] != null ? orbit.atmosphere : list[p].color;
                Tint(ring, new Color(c.r, c.g, c.b, atmosphereStrength * (globes[p] != null ? 0.55f : 1f)));
                halos[p] = ring.transform;
            }

            markerRoots[p] = new GameObject("Markers").transform;
            markerRoots[p].SetParent(roots[p], false);
            int count = list[p].levels != null ? list[p].levels.Length : 0;
            markers[p] = new Bullet[count];
            states[p] = new LevelState[count];
            for (int l = 0; l < count; l++) markers[p][l] = NewBullet("Level" + l, markerRoots[p], MarkerDirection(l, count));

            lines[p] = new LineRenderer[Mathf.Max(0, count - 1)];
            for (int l = 0; l < lines[p].Length; l++)
                lines[p][l] = NewLine("Path" + l, markerRoots[p], MarkerDirection(l, count), MarkerDirection(l + 1, count));
        }

        if (glow != null) BuildStars(glow);

        var camGo = new GameObject("PlanetCamera");
        camGo.transform.SetParent(stage.transform, false);
        camTransform = camGo.transform;
        cam = camGo.AddComponent<Camera>();
        cam.depth = 10f;                                  // above the menu camera, which keeps clearing the whole screen
        cam.clearFlags = CameraClearFlags.SolidColor;     // URP draws a camera with a viewport rect into its own texture first, so this clears only that rect
        cam.backgroundColor = backgroundColor;
        cam.fieldOfView = fieldOfView;
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 100f;
        cam.enabled = false;                              // until the view rect is known
        return true;
    }

    // The baked look of a planet: null when it has none (then it wears its ground material).
    Material NewGlobe(PlanetDef planet)
    {
        if (!planet.orbit.hasMap) return null;
        var map = Resources.Load<Texture2D>("Planets/" + planet.id + "_Surface");
        var source = Resources.Load<Material>("PlanetSurface");   // keeps the shader in the build
        if (map == null || source == null) return null;
        var mat = new Material(source);
        mat.SetTexture(BaseMap, map);
        mat.SetTexture(NormalMap, Resources.Load<Texture2D>("Planets/" + planet.id + "_Normal"));
        mat.SetVector(SunDir, sunDirection.normalized);
        mat.SetColor("_Air", planet.orbit.atmosphere);
        owned.Add(mat);
        globeGraphics = -1;
        return mat;
    }

    // Clouds and dust: one see-through sphere, a child of the globe so it turns with it.
    Material NewClouds(PlanetDef planet, Transform globe)
    {
        var map = Resources.Load<Texture2D>("Planets/" + planet.id + "_Air");
        var source = Resources.Load<Material>("PlanetClouds");
        if (map == null || source == null) return null;
        var mat = new Material(source);
        mat.SetTexture(BaseMap, map);
        mat.SetVector(SunDir, sunDirection.normalized);
        mat.SetColor("_DustColor", planet.orbit.dustColor);
        mat.SetFloat("_DustAmount", planet.orbit.dust);
        mat.SetFloat("_CloudAmount", planet.orbit.clouds);
        owned.Add(mat);
        MeshRenderer r = NewQuad("Clouds", globe, mat, 0);
        r.GetComponent<MeshFilter>().sharedMesh = sphere;
        r.transform.localScale = Vector3.one * AirHeight;
        return mat;
    }

    // LOW leaves out the relief. Followed live, the setting can change while the page is open.
    void ApplyGlobeGraphics()
    {
        if (globeGraphics == PerformanceSettings.CurrentGraphics) return;
        globeGraphics = PerformanceSettings.CurrentGraphics;
        foreach (Material m in globes)
        {
            if (m == null) continue;
            if (globeGraphics > 0) m.EnableKeyword("_NORMALMAP");
            else m.DisableKeyword("_NORMALMAP");
        }
    }

    // One mesh of small camera-facing quads, built once with a fixed seed (the same sky every time): one draw call.
    // The camera moves but never turns, so the quads always face it, and the distance gives a little parallax.
    void BuildStars(Material glow)
    {
        int n = Mathf.Max(0, starCount);
        var verts = new Vector3[n * 4];
        var uvs = new Vector2[n * 4];
        var colors = new Color32[n * 4];
        var tris = new int[n * 6];
        var rng = new System.Random(7);
        for (int i = 0; i < n; i++)
        {
            float x = ((float)rng.NextDouble() - 0.5f) * starFieldSize.x;
            float y = ((float)rng.NextDouble() - 0.5f) * starFieldSize.y;
            float h = Mathf.Lerp(starSizeRange.x, starSizeRange.y, (float)(rng.NextDouble() * rng.NextDouble())) * 0.5f;   // mostly small
            float b = Mathf.Lerp(0.35f, 1f, (float)rng.NextDouble());
            double tint = rng.NextDouble();   // most stars white, some a little blue or warm
            Color c = tint < 0.15 ? new Color(0.75f, 0.85f, 1f) : tint < 0.25 ? new Color(1f, 0.85f, 0.65f) : Color.white;
            Color32 col = new Color(c.r * b, c.g * b, c.b * b, 1f);
            int v = i * 4;
            verts[v] = new Vector3(x - h, y - h, 0f); verts[v + 1] = new Vector3(x - h, y + h, 0f);
            verts[v + 2] = new Vector3(x + h, y + h, 0f); verts[v + 3] = new Vector3(x + h, y - h, 0f);
            uvs[v] = new Vector2(0f, 0f); uvs[v + 1] = new Vector2(0f, 1f); uvs[v + 2] = new Vector2(1f, 1f); uvs[v + 3] = new Vector2(1f, 0f);
            colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = col;
            int t = i * 6;
            tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2; tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
        }
        var mesh = new Mesh { name = "Stars" };
        mesh.vertices = verts; mesh.uv = uvs; mesh.colors32 = colors; mesh.triangles = tris;
        mesh.RecalculateBounds();
        owned.Add(mesh);

        var go = new GameObject("Stars", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(stage.transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, starDistance);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = glow;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    void OnDestroy()
    {
        for (int i = 0; i < owned.Count; i++) if (owned[i] != null) Destroy(owned[i]);
        owned.Clear();
    }

    // The assigned material, else the render pipeline's default (editor only), like MapBuilder does.
    // It only shows on planets without a ground material of their own, so only they make its absence a problem.
    Material FindMaterial(PlanetDef[] list)
    {
        if (planetMaterial != null) return planetMaterial;
        if (!Application.isEditor && System.Array.Exists(list, p => p.groundMaterial == null))
            Debug.LogError("PlanetView has no Planet Material assigned, so the planets may be pink in this build. Drag a URP Lit material into the slot.", this);
        var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        return pipeline != null ? pipeline.defaultMaterial : null;
    }

    Renderer NewSphere(string name, Transform parent, Material mat, Color color)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = sphere;   // the built-in one shows corners this close; its collider stays
        Renderer r = go.GetComponent<Renderer>();
        if (mat != null) r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        Tint(r, color);
        return r;
    }

    // A sphere of radius 0.5 like the built-in one, only finer. The texture wraps the same way (u = 0.25 faces -Z, v = 1
    // is the north pole), and the tangents let the ground's normal map work.
    Mesh NewSphereMesh()
    {
        const int row = Meridians + 1;   // the first and last column share a place but not a u
        var verts = new Vector3[row * (Parallels + 1)];
        var normals = new Vector3[verts.Length];
        var tangents = new Vector4[verts.Length];
        var uvs = new Vector2[verts.Length];
        var tris = new int[Meridians * Parallels * 6];
        int t = 0;
        for (int y = 0; y <= Parallels; y++)
            for (int x = 0; x <= Meridians; x++)
            {
                int i = y * row + x;
                float u = x / (float)Meridians, v = y / (float)Parallels;
                float around = u * 2f * Mathf.PI, up = (v - 0.5f) * Mathf.PI;
                float cos = Mathf.Cos(around), sin = Mathf.Sin(around);
                normals[i] = new Vector3(-cos * Mathf.Cos(up), Mathf.Sin(up), -sin * Mathf.Cos(up));
                verts[i] = normals[i] * 0.5f;
                tangents[i] = new Vector4(sin, 0f, -cos, -1f);
                uvs[i] = new Vector2(u, v);
                if (x == Meridians || y == Parallels) continue;
                tris[t++] = i; tris[t++] = i + row; tris[t++] = i + row + 1;
                tris[t++] = i; tris[t++] = i + row + 1; tris[t++] = i + 1;
            }
        var mesh = new Mesh { name = "PlanetSphere" };
        mesh.vertices = verts; mesh.normals = normals; mesh.tangents = tangents; mesh.uv = uvs; mesh.triangles = tris;
        mesh.RecalculateBounds();
        owned.Add(mesh);
        return mesh;
    }

    void Tint(Renderer r, Color c)
    {
        block.SetColor(BaseColor, c);
        r.SetPropertyBlock(block);
    }

    // ---- Level route -----------------------------------------------------------------

    // Level i of n on the front of the planet (the side that faces -Z, towards the camera): a zigzag from left to right,
    // so the lines between levels never cross and the same level always gets the same spot.
    public static Vector3 MarkerDirection(int i, int n)
    {
        float yaw = n > 1 ? Mathf.Lerp(-RouteAngle, RouteAngle, i / (float)(n - 1)) * Mathf.Deg2Rad : 0f;
        float pitch = n > 1 ? (i % 2 == 0 ? -RouteZigzag : RouteZigzag) * Mathf.Deg2Rad : 0f;
        return new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), -Mathf.Cos(yaw) * Mathf.Cos(pitch));
    }

    // Flat layers lying on the planet, facing outward. The root's local +Z points into the planet, so nothing is mirrored.
    Bullet NewBullet(string name, Transform parent, Vector3 direction)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = direction * (planetRadius + MarkerLift);
        go.transform.localRotation = Quaternion.LookRotation(-direction, Vector3.up);
        go.transform.localScale = Vector3.one * bulletSize;
        go.AddComponent<SphereCollider>().radius = touchRadius / bulletSize;   // the scale shrinks it to touchRadius in the world

        var b = new Bullet { root = go.transform };
        b.plate = NewQuad("Plate", b.root, plateArt, PlateOrder);
        b.plate.transform.localScale = Vector3.one * PlateSize;
        b.ring = NewQuad("Ring", b.root, ringArt, RingOrder);
        b.turn = b.ring.transform;
        b.turn.localScale = Vector3.one * RingSize;
        b.icon = NewQuad("Icon", b.root, null, IconOrder);
        return b;
    }

    MeshRenderer NewQuad(string name, Transform parent, Material mat, int order)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = quad;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.sortingOrder = order;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return r;
    }

    // An arc over the surface from one level to the next, a little raised in the middle and faded out at both ends,
    // where it meets the bullets.
    LineRenderer NewLine(string name, Transform parent, Vector3 from, Vector3 to)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.widthMultiplier = lineWidth;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.sortingOrder = LineOrder;
        line.textureMode = LineTextureMode.Tile;

        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.14f), new GradientAlphaKey(1f, 0.86f), new GradientAlphaKey(0f, 1f) });
        line.colorGradient = fade;

        float radius = planetRadius + LineLift;
        // shortcut: trimmed for the normal bullet size; a selected bullet covers the line's ends.
        float trim = Mathf.Min(0.45f, bulletSize * 0.55f / (Vector3.Angle(from, to) * Mathf.Deg2Rad * radius));
        line.positionCount = LinePoints;
        for (int i = 0; i < LinePoints; i++)
        {
            float t = i / (LinePoints - 1f);
            line.SetPosition(i, Vector3.Slerp(from, to, Mathf.Lerp(trim, 1f - trim, t)) * (radius + LineArch * Mathf.Sin(t * Mathf.PI)));
        }
        return line;
    }

    // ---- Art (drawn once in code, shared by all bullets and lines) ------------------------

    // GroundFx is a see-through URP particle material already in the build, so its shader variant is never stripped.
    // It is cloned once per texture. Distances below are in texels, from the middle of the texture.
    void BuildArt()
    {
        quad = new Mesh { name = "BulletQuad" };
        quad.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f) };
        quad.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
        quad.colors32 = new[] { new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) };
        quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        owned.Add(quad);

        Material source = Resources.Load<Material>("GroundFx");
        plateArt = NewArt(source, 256, 256, false, PlateTexel);
        ringArt = NewArt(source, 256, 256, false, RingTexel);
        checkArt = NewArt(source, 256, 256, false, q => IconTexel(q, Mathf.Min(
            Segment(q, new Vector2(-50f, 0f), new Vector2(-16f, -34f)),
            Segment(q, new Vector2(-16f, -34f), new Vector2(52f, 36f))) - 8f, 1f));
        chevronArt = NewArt(source, 256, 256, false, ChevronTexel);
        lockArt = NewArt(source, 256, 256, false, q => IconTexel(q, PadlockDistance(q), 1f));
        pulseArt = NewArt(source, 128, 128, false, PulseTexel);
        flowLine = NewArt(source, 128, 64, true, FlowTexel);
        dashedLine = NewArt(source, 128, 64, true, DashTexel);
    }

    Material NewArt(Material source, int width, int height, bool repeats, System.Func<Vector2, Color> texel)
    {
        var pixels = new Color32[width * height];
        // Rows are independent and the texel functions only do maths, so they share the phone's cores: the page opens sooner.
        System.Threading.Tasks.Parallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
                pixels[y * width + x] = texel(new Vector2(x + 0.5f - width * 0.5f, y + 0.5f - height * 0.5f));
        });
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, true)
        {
            wrapModeU = repeats ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
            wrapModeV = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 4   // the outer bullets are seen at an angle
        };
        tex.SetPixels32(pixels);
        tex.Apply(true, true);   // mipmaps; no readable copy kept in memory
        owned.Add(tex);

        var mat = new Material(source);
        mat.SetTexture(BaseMap, tex);
        mat.SetColor(BaseColor, Color.white);
        owned.Add(mat);
        return mat;
    }

    // Paints "top" over "under" (straight alpha).
    static Color Over(Color under, Color top)
    {
        float rest = under.a * (1f - top.a), a = top.a + rest;
        if (a <= 0f) return top;
        return new Color((top.r * top.a + under.r * rest) / a, (top.g * top.a + under.g * rest) / a, (top.b * top.a + under.b * rest) / a, a);
    }

    static Color White(float alpha) => new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
    static float Cover(float distance) => Mathf.Clamp01(0.5f - distance);   // one texel of smoothing at an edge
    static float Fall(float distance, float length) => Mathf.Exp(-Mathf.Max(distance, 0f) / length);

    static float Segment(Vector2 q, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        return (q - a - ab * Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude)).magnitude;
    }

    // Distance to an arc around the middle with round ends; angles in degrees.
    static float Arc(Vector2 q, float radius, float middle, float halfSpan)
    {
        float angle = Mathf.Atan2(q.y, q.x) * Mathf.Rad2Deg;
        float nearest = (middle + Mathf.Clamp(Mathf.DeltaAngle(middle, angle), -halfSpan, halfSpan)) * Mathf.Deg2Rad;
        return (q - new Vector2(Mathf.Cos(nearest), Mathf.Sin(nearest)) * radius).magnitude;
    }

    // Dark glass with a lit centre, a thin bright rim glowing inwards, tick marks, and a soft shadow on the ground.
    // Tinting colours the light parts and leaves the dark glass dark.
    static Color PlateTexel(Vector2 q)
    {
        const float radius = 256f * 0.5f / PlateSize;
        float r = q.magnitude, t = r / radius;
        if (r >= 127f) return Color.clear;
        float past = Mathf.Max(r - radius, 0f) / 15f;
        var c = new Color(0f, 0f, 0f, 0.6f * Mathf.Exp(-past * past) * Mathf.Clamp01((127f - r) / 8f));   // contact shadow

        Color glass = Color.Lerp(new Color(0.2f, 0.3f, 0.38f), new Color(0.04f, 0.07f, 0.11f), t * t);
        glass.a = 0.9f * Cover(r - radius);
        c = Over(c, glass);
        if (r > radius + 2f) return c;

        c = Over(c, White(0.6f * Fall(radius - r, 11f) * Cover(r - radius)));       // inner glow
        c = Over(c, White(0.22f * Cover(Mathf.Abs(r - radius * 0.66f) - 0.8f)));    // faint inner circle
        float degrees = Mathf.Atan2(q.y, q.x) * Mathf.Rad2Deg;
        bool major = Mathf.Abs(Mathf.DeltaAngle(degrees, Mathf.Round(degrees / 90f) * 90f)) < 5f;
        float across = Mathf.Abs(Mathf.DeltaAngle(degrees, Mathf.Round(degrees / 10f) * 10f)) * Mathf.Deg2Rad * r;
        float along = Mathf.Max(radius * (major ? 0.72f : 0.79f) - r, r - radius * 0.87f);
        c = Over(c, White((major ? 0.8f : 0.4f) * Cover(Mathf.Max(across - 1.1f, along))));
        return Over(c, White(Cover(Mathf.Abs(r - radius + 2f) - 2f)));              // rim
    }

    // Three thin arcs and one thicker accent outside them, each with a little glow and a dark edge for bright ground.
    static Color RingTexel(Vector2 q)
    {
        const float unit = 256f / RingSize;   // texels per bullet diameter
        float thin = Mathf.Min(Arc(q, unit * 0.565f, 90f, 44f), Mathf.Min(Arc(q, unit * 0.565f, 210f, 44f), Arc(q, unit * 0.565f, 330f, 44f))) - 1.8f;
        float thick = Arc(q, unit * 0.645f, 35f, 27f) - 3.6f;
        float d = Mathf.Min(thin, thick);
        if (d > 24f) return White(0f);
        var c = new Color(0f, 0f, 0f, 0.5f * Fall(d, 4f));
        c = Over(c, White(0.35f * Fall(d, 3.5f)));
        return Over(c, White(Cover(d)));
    }

    // An icon: a soft glow around the shape, then the shape, a little darker towards its bottom.
    static Color IconTexel(Vector2 q, float d, float strength)
    {
        if (d > 48f) return White(0f);   // past the glow
        Color c = White(0.35f * strength * Fall(d, 8f) * Mathf.Clamp01((120f - q.magnitude) / 20f));
        float light = Mathf.Lerp(0.72f, 1f, Mathf.Clamp01((q.y + 45f) / 90f));
        return Over(c, new Color(light, light, light, strength * Cover(d)));
    }

    // Two forward chevrons, the one behind fainter.
    static Color ChevronTexel(Vector2 q)
    {
        float front = Mathf.Min(Segment(q, new Vector2(4f, 40f), new Vector2(44f, 0f)), Segment(q, new Vector2(44f, 0f), new Vector2(4f, -40f))) - 8.5f;
        float back = Mathf.Min(Segment(q, new Vector2(-36f, 40f), new Vector2(4f, 0f)), Segment(q, new Vector2(4f, 0f), new Vector2(-36f, -40f))) - 8.5f;
        return Over(IconTexel(q, back, 0.55f), IconTexel(q, front, 1f));
    }

    // A rounded body with a keyhole cut out, and an arch on two legs for the shackle.
    static float PadlockDistance(Vector2 q)
    {
        Vector2 d = new Vector2(Mathf.Abs(q.x) - 27f, Mathf.Abs(q.y + 19f) - 19f);   // body half size 36 x 28, corners 9
        float body = Vector2.Max(d, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0f) - 9f;
        float keyhole = Mathf.Min((q - new Vector2(0f, -13f)).magnitude - 8.5f, Segment(q, new Vector2(0f, -15f), new Vector2(0f, -31f)) - 4f);
        float shackle = (q.y > 22f ? Mathf.Abs((q - new Vector2(0f, 22f)).magnitude - 21f)
                                   : Segment(new Vector2(Mathf.Abs(q.x), q.y), new Vector2(21f, 6f), new Vector2(21f, 22f))) - 5f;
        return Mathf.Min(Mathf.Max(body, -keyhole), shackle);
    }

    // The atmosphere seen from outside: clear over most of the planet, thickening towards its edge, brightest right on
    // the edge, then a thin bright layer and a wide faint glow that reaches exactly zero inside the quad. The brightness
    // is stored gamma-encoded in the colour, which keeps the faint tail free of visible steps.
    // With a sun direction it is the thin air of a baked planet: a tight layer, bright towards the sun, faint away
    // from it (the globe's own shader tints its rim, so little lies over the disc).
    static Color AirTexel(Vector2 q, float scale, Vector2 towardsSun)
    {
        float r = q.magnitude / 128f * scale;   // in planet radii, as seen: 1 = the planet's edge
        bool thin = towardsSun != Vector2.zero;
        float end = scale * 0.97f, a = 0f;
        if (r <= 1f)
        {
            float t = Mathf.Clamp01((r - (thin ? 0.9f : 0.78f)) / (thin ? 0.1f : 0.22f));
            a = t * t * t;
        }
        else if (r < end)
        {
            float fade = (end - r) / (end - 1f);
            a = thin ? (0.7f * Mathf.Exp((1f - r) / 0.022f) + 0.3f * Mathf.Exp((1f - r) / 0.08f)) * fade * fade
                     : (0.55f * Mathf.Exp((1f - r) / 0.045f) + 0.45f * Mathf.Exp((1f - r) / 0.22f)) * fade * fade;
        }
        if (thin) a *= Mathf.Lerp(0.12f, 1.1f, Mathf.SmoothStep(0f, 1f, Vector2.Dot(q.normalized, towardsSun) * 0.62f + 0.5f));
        float v = Mathf.Pow(Mathf.Clamp01(a * 0.7f), 1f / 2.2f);
        return new Color(v, v, v, 1f);
    }

    // A thin circle with a short trail inside it.
    static Color PulseTexel(Vector2 q)
    {
        float gap = 56f - q.magnitude;   // inside is positive
        float a = Cover(Mathf.Abs(gap) - 1.5f) + (gap > 0f ? 0.45f * Fall(gap, 11f) : 0.6f * Fall(-gap, 2f));
        return White(a);
    }

    // The completed route: a near-white core, coloured glow and dark edge, with a light pulse once per repeat.
    Color FlowTexel(Vector2 q)
    {
        float d = Mathf.Abs(q.y) / 32f;   // 0 in the middle of the line, 1 at its edge
        float u = q.x / 64f;              // -1..1 along one repeat
        float pulse = Mathf.Exp(-u * u * 18f);
        var c = new Color(0f, 0.02f, 0.04f, 0.6f * Mathf.Clamp01((1f - d) * 2.2f));
        Color tone = completedTone;
        tone.a = Mathf.Clamp01((0.48f + 0.05f * pulse - d) * 14f) * 0.92f + 0.35f * pulse * Mathf.Clamp01(1f - d * 1.3f);
        c = Over(c, tone);
        return Over(c, White(Mathf.Clamp01((0.14f + 0.09f * pulse - d) * 12f) * (0.75f + 0.25f * pulse)));
    }

    // The way to the current level: one rounded dash per repeat, with the same layers.
    Color DashTexel(Vector2 q)
    {
        float unit = lineWidth / 64f;   // world units per texel across the line
        var p = new Vector2(q.x / 128f * DashPeriod, q.y * unit);
        float d = Segment(p, new Vector2(-0.03f, 0f), new Vector2(0.03f, 0f));
        var c = new Color(0f, 0.02f, 0.04f, 0.65f * Mathf.Clamp01((0.065f - d) / 0.035f));
        Color tone = currentTone;
        tone.a = Mathf.Clamp01((0.027f - d) / unit + 0.5f) + 0.35f * Fall(d - 0.027f, 0.012f);
        c = Over(c, tone);
        return Over(c, White(0.85f * Mathf.Clamp01((0.009f - d) / unit + 0.5f)));
    }

    // ---- Taps ------------------------------------------------------------------------

    void OnTap(Vector2 screenPosition)
    {
        if (!shown || !cam.enabled) return;
        if (!Physics.Raycast(cam.ScreenPointToRay(screenPosition), out RaycastHit hit, 100f)) return;

        Transform t = hit.transform;
        if (Focus >= 0)
        {
            Bullet[] list = markers[Focus];
            for (int l = 0; l < list.Length; l++)
                if (list[l].root == t) { SelectedLevel = l; Changed?.Invoke(); return; }
        }
        for (int p = 0; p < bodies.Length; p++)
            if (bodies[p] == t && p != Focus) { Focus = p; SelectedLevel = -1; Changed?.Invoke(); return; }
    }

    // ---- Per frame (only while the stage is on) --------------------------------------------

    void LateUpdate()
    {
        if (!shown) return;

        UpdateViewport();
        float dt = Time.unscaledDeltaTime;   // unscaled here and below: the capture screen shows the planet over a paused game

        // The zoomed planet sits left of the camera's middle, so its front must turn by this angle to look at the camera.
        float side = (0.5f - planetScreenX) * 2f * zoomDistance * Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) * cam.aspect;
        float faceAngle = -Mathf.Atan2(side, zoomDistance) * Mathf.Rad2Deg;

        for (int p = 0; p < roots.Length; p++)
        {
            spin[p] = p == Focus ? Mathf.MoveTowardsAngle(Mathf.Repeat(spin[p], 360f), faceAngle, faceSpeed * dt)
                                 : spin[p] + spinSpeed * dt;
            roots[p].localRotation = Quaternion.Euler(0f, spin[p], 0f);
            if (clouds[p] != null) clouds[p].SetFloat(Drift, Mathf.Repeat(Time.unscaledTime * planets[p].orbit.drift / 360f, 1f));
        }
        ApplyGlobeGraphics();

        if (Focus >= 0)
        {
            if (SelectedLevel != styledSelected) StyleRings();
            Quaternion turn = Quaternion.Euler(0f, 0f, -35f * Time.unscaledTime);
            Bullet[] list = markers[Focus];
            for (int l = 0; l < list.Length; l++)
            {
                list[l].root.localScale = Vector3.one * (bulletSize * (l == SelectedLevel ? selectedScale : 1f));
                if (l == current || l == SelectedLevel) list[l].turn.localRotation = turn;
            }
            AnimateRoute();
        }

        // The camera looks along +Z; zooming only moves it. The zoomed planet is shifted left, so the side panel fits on the right.
        Vector3 goal;
        if (Focus >= 0) goal = roots[Focus].position + new Vector3(side, 0f, -zoomDistance);
        else goal = stage.transform.position + new Vector3(0f, 0f, -overviewDistance);

        Vector3 pos = snap ? goal : Vector3.SmoothDamp(camTransform.position, goal, ref camVelocity, glideTime, Mathf.Infinity, dt);
        if (snap) camVelocity = Vector3.zero;
        snap = false;
        camTransform.SetPositionAndRotation(pos, Quaternion.identity);
        PlaceHalos(pos);
    }

    // Each atmosphere quad faces the camera at the planet's nearest point, sized so that the planet's outline, as the
    // perspective camera sees it, falls exactly on the texture's edge circle. So the glow is even wherever the planet
    // is on screen. The camera never gets closer than zoomDistance - planetRadius, far beyond its near plane.
    void PlaceHalos(Vector3 eye)
    {
        for (int p = 0; p < halos.Length; p++)
        {
            if (halos[p] == null) continue;
            Vector3 to = roots[p].position - eye;
            float distance = to.magnitude, front = distance - planetRadius;
            float outline = front * planetRadius / Mathf.Sqrt(distance * distance - planetRadius * planetRadius);   // its radius there
            halos[p].SetPositionAndRotation(eye + to * (front / distance), Quaternion.LookRotation(to));
            halos[p].localScale = Vector3.one * (2f * outline * haloScales[p]);
        }
    }

    // The moving parts: the light in the lines, and the radar pulse on the current level.
    void AnimateRoute()
    {
        flowLine.SetTextureOffset(BaseMap, new Vector2(-Mathf.Repeat(Time.unscaledTime * FlowSpeed, 1f), 0f));     // towards the later level
        dashedLine.SetTextureOffset(BaseMap, new Vector2(-Mathf.Repeat(Time.unscaledTime * DashSpeed, 1f), 0f));
        if (current < 0) return;

        Transform at = markers[Focus][current].root;
        float size = at.localScale.x;

        float wave = Mathf.Repeat(Time.unscaledTime * pulseSpeed / (2f * Mathf.PI), 1f);
        Transform ring = pulseRing.transform;
        ring.SetPositionAndRotation(at.position, at.rotation);
        ring.localScale = Vector3.one * (size * Mathf.Lerp(1.2f, 2.3f, wave));
        Color c = currentTone;
        c.a = (1f - wave) * Mathf.Clamp01(wave * 8f);
        Tint(pulseRing, c);
    }

    // Camera.rect = the view area on screen, in 0..1. Computed from the UI every frame (four corners, no allocation),
    // because the first frame after a page is built can still have an unsized canvas; the rect is only written when it changes.
    void UpdateViewport()
    {
        if (viewArea == null) { cam.enabled = false; return; }

        viewArea.GetWorldCorners(corners);   // an overlay canvas: these are screen pixels
        Rect r = Rect.MinMaxRect(Mathf.Clamp01(corners[0].x / Screen.width), Mathf.Clamp01(corners[0].y / Screen.height),
                                 Mathf.Clamp01(corners[2].x / Screen.width), Mathf.Clamp01(corners[2].y / Screen.height));
        if (r != lastRect) { cam.rect = r; lastRect = r; }
        cam.enabled = r.width > 0.01f && r.height > 0.01f;
    }
}

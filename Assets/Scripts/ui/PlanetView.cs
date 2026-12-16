using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// The live 3D part of the PLANETS page: the planets as spheres in space, filmed by its own camera that fills a rectangle
// of the menu UI. Put it on the same object as MainMenu and drag in the material below (MainMenu adds it by itself if missing).
// Overview: all planets side by side, turning slowly. Tap a planet and the camera glides to it, the planet turns its
// front to the camera and its levels appear as small markers (grey = locked, orange = available, green = completed).
// Tap a marker to select that level. The stage is switched off whole (no rendering, no scripts) when the page is not shown.
// Look: each planet wears its ground material, with a soft glow of its colour behind it (the atmosphere),
// in front of a field of stars. Glow and stars use the shared additive VfxParticle material: no extra assets.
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
    [SerializeField, Tooltip("Size of the atmosphere glow compared with the planet")] float atmosphereScale = 3f;
    [SerializeField, Range(0f, 1f)] float atmosphereStrength = 0.9f;
    [SerializeField, Tooltip("Degrees per second a planet turns its front to the camera when zoomed")] float faceSpeed = 180f;

    [Header("Stars")]
    [SerializeField] int starCount = 350;
    [SerializeField, Tooltip("Width and height of the star field, in world units")] Vector2 starFieldSize = new Vector2(150f, 75f);
    [SerializeField, Tooltip("How far behind the planets the stars are")] float starDistance = 40f;
    [SerializeField] Vector2 starSizeRange = new Vector2(0.2f, 0.7f);

    [Header("Level markers")]
    [SerializeField] float markerSize = 0.4f;
    [SerializeField, Tooltip("Tap radius around a marker, in world units (bigger than the marker so a finger can hit it)")] float touchRadius = 0.5f;
    [SerializeField, Range(20f, 80f), Tooltip("Markers spread over a cap of the planet this many degrees wide (seen from its centre)")] float capAngle = 60f;
    [SerializeField] float selectedScale = 1.5f;
    [SerializeField, Tooltip("Available markers swell and shrink by this fraction")] float pulseAmount = 0.2f;
    [SerializeField] float pulseSpeed = 4f;
    [SerializeField] Color lockedColor = new Color(0.4f, 0.4f, 0.45f);
    [SerializeField] Color availableColor = new Color(1f, 0.65f, 0.15f);
    [SerializeField] Color completedColor = new Color(0.25f, 0.8f, 0.4f);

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

    GameObject stage;
    Camera cam;
    Transform camTransform;
    bool buildFailed, shown, snap;

    PlanetDef[] planets;
    Transform[] roots, bodies, markerRoots;
    Renderer[][] markers;
    bool[][] available;
    float[] spin;
    MaterialPropertyBlock block;   // made in Build: Unity forbids creating it in a field initializer
    readonly System.Collections.Generic.List<Object> owned = new System.Collections.Generic.List<Object>();   // runtime materials and the star mesh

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

    // Switches the stage on, fills the given UI rectangle with the camera and recolours the markers.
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

        for (int p = 0; p < planets.Length; p++)
        {
            markerRoots[p].gameObject.SetActive(p == Focus);
            if (p != Focus) continue;
            PlanetDef def = planets[p];
            for (int l = 0; l < markers[p].Length; l++)
            {
                bool unlocked = Campaign.IsUnlocked(def, l);
                bool done = Inventory.IsCompleted(def.levels[l]);
                available[p][l] = unlocked && !done;
                Tint(markers[p][l], done ? completedColor : unlocked ? availableColor : lockedColor);
            }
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
        Material mat = FindMaterial();
        Material glow = Resources.Load<Material>("VfxParticle");   // additive, soft round texture
        block = new MaterialPropertyBlock();

        stage = new GameObject("PlanetStage");
        stage.SetActive(false);   // nothing renders until Show
        stage.transform.position = stagePosition;

        int n = list.Length;
        roots = new Transform[n]; bodies = new Transform[n]; markerRoots = new Transform[n];
        markers = new Renderer[n][]; available = new bool[n][]; spin = new float[n];
        for (int p = 0; p < n; p++)
        {
            roots[p] = new GameObject("Planet" + p).transform;
            roots[p].SetParent(stage.transform, false);
            roots[p].localPosition = new Vector3((p - (n - 1) * 0.5f) * planetSpacing, 0f, 0f);

            // The body is scaled, so the markers are not its children (they would be squashed with it).
            Material surface = list[p].groundMaterial;
            if (surface != null)
            {
                surface = new Material(surface) { mainTextureScale = surfaceTiling };
                owned.Add(surface);
            }
            Renderer body = NewSphere("Body", roots[p], surface != null ? surface : mat, surface != null ? Color.white : list[p].color);
            body.transform.localScale = Vector3.one * (planetRadius * 2f);
            bodies[p] = body.transform;

            // The atmosphere: a soft additive disc just behind the planet, so only its rim shows around the edge.
            // A child of the stage, not of the spinning root, so it always faces the camera (which never rotates).
            if (glow != null)
            {
                GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Quad);
                halo.name = "Atmosphere" + p;
                Destroy(halo.GetComponent<Collider>());   // taps must reach the planet
                halo.transform.SetParent(stage.transform, false);
                halo.transform.localPosition = roots[p].localPosition + new Vector3(0f, 0f, planetRadius);
                halo.transform.localScale = Vector3.one * (planetRadius * 2f * atmosphereScale);
                Renderer hr = halo.GetComponent<Renderer>();
                hr.sharedMaterial = glow;
                hr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                hr.receiveShadows = false;
                Color c = list[p].color;
                Tint(hr, new Color(c.r, c.g, c.b, atmosphereStrength));
            }

            markerRoots[p] = new GameObject("Markers").transform;
            markerRoots[p].SetParent(roots[p], false);
            int count = list[p].levels != null ? list[p].levels.Length : 0;
            markers[p] = new Renderer[count];
            available[p] = new bool[count];
            for (int l = 0; l < count; l++)
            {
                Renderer m = NewSphere("Level" + l, markerRoots[p], mat, lockedColor);
                m.transform.localPosition = MarkerDirection(l, count) * planetRadius;
                m.GetComponent<SphereCollider>().radius = touchRadius / markerSize;   // the scale shrinks it to touchRadius in the world
                markers[p][l] = m;
            }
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
    Material FindMaterial()
    {
        if (planetMaterial != null) return planetMaterial;
        if (!Application.isEditor)
            Debug.LogError("PlanetView has no Planet Material assigned, so the planets may be pink in this build. Drag a URP Lit material into the slot.", this);
        var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        return pipeline != null ? pipeline.defaultMaterial : null;
    }

    Renderer NewSphere(string name, Transform parent, Material mat, Color color)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = name;
        go.transform.SetParent(parent, false);
        Renderer r = go.GetComponent<Renderer>();
        if (mat != null) r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        go.transform.localScale = Vector3.one * markerSize;   // markers; the planet body overrides this
        Tint(r, color);
        return r;
    }

    void Tint(Renderer r, Color c)
    {
        block.SetColor(BaseColor, c);
        r.SetPropertyBlock(block);
    }

    // Level i of n on the front of the planet (the side that faces -Z, towards the camera): level 1 in the middle, the others
    // in a spiral around it (golden angle), so any count spreads evenly and the same level always gets the same spot.
    Vector3 MarkerDirection(int i, int n)
    {
        float polar = Mathf.Sqrt(i / (float)n) * capAngle * Mathf.Deg2Rad;
        float around = i * 2.39996f;
        float s = Mathf.Sin(polar);
        return new Vector3(s * Mathf.Cos(around), s * Mathf.Sin(around), -Mathf.Cos(polar));
    }

    // ---- Taps ------------------------------------------------------------------------

    void OnTap(Vector2 screenPosition)
    {
        if (!shown || !cam.enabled) return;
        if (!Physics.Raycast(cam.ScreenPointToRay(screenPosition), out RaycastHit hit, 100f)) return;

        Transform t = hit.transform;
        if (Focus >= 0)
        {
            Renderer[] list = markers[Focus];
            for (int l = 0; l < list.Length; l++)
                if (list[l].transform == t) { SelectedLevel = l; Changed?.Invoke(); return; }
        }
        for (int p = 0; p < bodies.Length; p++)
            if (bodies[p] == t && p != Focus) { Focus = p; SelectedLevel = -1; Changed?.Invoke(); return; }
    }

    // ---- Per frame (only while the stage is on) --------------------------------------------

    void LateUpdate()
    {
        if (!shown) return;

        UpdateViewport();
        float dt = Time.deltaTime;

        for (int p = 0; p < roots.Length; p++)
        {
            spin[p] = p == Focus ? Mathf.MoveTowardsAngle(Mathf.Repeat(spin[p], 360f), 0f, faceSpeed * dt)
                                 : spin[p] + spinSpeed * dt;
            roots[p].localRotation = Quaternion.Euler(0f, spin[p], 0f);
        }

        if (Focus >= 0)
        {
            float pulse = 1f + pulseAmount * Mathf.Sin(Time.time * pulseSpeed);
            Renderer[] list = markers[Focus];
            for (int l = 0; l < list.Length; l++)
                list[l].transform.localScale = Vector3.one * (markerSize * (l == SelectedLevel ? selectedScale : 1f) * (available[Focus][l] ? pulse : 1f));
        }

        // The camera looks along +Z; zooming only moves it. The zoomed planet is shifted left, so the side panel fits on the right.
        Vector3 goal;
        if (Focus >= 0)
        {
            float halfWidth = zoomDistance * Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) * cam.aspect;
            goal = roots[Focus].position + new Vector3((0.5f - planetScreenX) * 2f * halfWidth, 0f, -zoomDistance);
        }
        else goal = stage.transform.position + new Vector3(0f, 0f, -overviewDistance);

        Vector3 pos = snap ? goal : Vector3.SmoothDamp(camTransform.position, goal, ref camVelocity, glideTime);
        if (snap) camVelocity = Vector3.zero;
        snap = false;
        camTransform.SetPositionAndRotation(pos, Quaternion.identity);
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

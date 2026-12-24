using UnityEngine;

// Builds the arena when the game starts: the ground and what stops you at its edge. With a MapLand asset the edge is
// its outline, with cliffs, mountains and sea around it (Landscape). Without one (hangar stage, SampleScene) it is a
// rectangle of colored boxes: a ground, a faint grid (so you can SEE movement) and a solid border with colliders.
// If the planet being played has a ground material, the ground uses it (tiled) and the grid is left out:
// the texture already shows movement.
// Put this on an empty object called "Map" at position (0, 0, 0).
public class MapBuilder : MonoBehaviour
{
    [Header("Size (world units, X by Z)")]
    public Vector2 size = new Vector2(60f, 40f);
    public float gridSpacing = 4f;
    public float borderThickness = 1.5f;
    public float wallHeight = 1.5f;

    // The outline and land of this level, from its LevelDef (the hangar stage sets it before Awake).
    // Null = a rectangle of this size with border walls.
    [System.NonSerialized] public MapLand land;

    // Built-in "Ignore Raycast": the barrier above a drop. Bullets and lines of sight pass, bodies do not.
    public const int OpenEdgeLayer = 2;

    [Header("Colors")]
    public Color groundColor = new Color(0.16f, 0.18f, 0.22f);
    public Color gridColor = new Color(0.23f, 0.26f, 0.31f);
    public Color borderColor = new Color(0.85f, 0.35f, 0.25f);

    [Header("Material (needed for phone builds)")]
    [Tooltip("A Lit material from your project (Universal Render Pipeline/Lit in a URP project). Without it the map can turn pink in a build")]
    public Material baseMaterial;
    [HideInInspector] public bool scenery = true;   // light, ground cover and obstacles; the hangar stage turns it off and adds its own

    public Vector2 Size => size;

    // True if the point (X/Z only) is inside the playable area, at least margin metres from its edge.
    public bool Contains(Vector3 point, float margin = 0f)
    {
        float x = point.x - transform.position.x, z = point.z - transform.position.z;
        if (land != null) return land.SignedDistance(x, z) >= margin;
        return Mathf.Abs(x) <= size.x * 0.5f - margin && Mathf.Abs(z) <= size.y * 0.5f - margin;
    }

    Material groundMat, gridMat, borderMat;
    bool wallTextured;
    readonly System.Collections.Generic.List<Mesh> wallMeshes = new System.Collections.Generic.List<Mesh>();

    void Awake()
    {
        Material baseMat = FindBaseMaterial();

        if (land == null && scenery)
        {
            LevelDef level = Campaign.LevelOfScene(gameObject.scene.name);
            if (level != null) land = level.LoadLand();
        }
        PlanetDef planet = land != null ? land.planet : CurrentPlanet();
        bool textured = planet != null && planet.groundMaterial != null;
        if (textured)
        {
            groundMat = new Material(planet.groundMaterial);
            groundMat.mainTextureScale = size / planet.groundTileSize;   // one tile per groundTileSize units
        }
        else groundMat = MakeMat(baseMat, groundColor);
        wallTextured = planet != null && planet.wallMaterial != null;
        borderMat = wallTextured ? new Material(planet.wallMaterial) : MakeMat(baseMat, borderColor);

        GameObject ground = BuildGround();
        if (land != null)
        {
            // The land mesh draws the ground too (it has canyons cut into it); the box only stays for its collider.
            ground.GetComponent<Renderer>().enabled = false;
            gameObject.AddComponent<Landscape>().Init(land);
        }
        else
        {
            if (!textured)
            {
                gridMat = MakeMat(baseMat, gridColor);
                BuildGrid();
            }
            BuildBorder();
        }

        // Both place themselves in Start, when the walls and mud of the level exist: first the obstacles, then the cover.
        if (!scenery || planet == null) return;
        if (planet.lighting.sunIntensity > 0f) gameObject.AddComponent<PlanetLighting>().Init(planet.lighting);
        if (planet.obstacles != null && planet.obstacles.Length > 0)
            gameObject.AddComponent<Obstacles>().Init(planet.obstacles, size, planet.obstacleSeed);
        if (planet.groundCover != null && planet.groundCover.Length > 0)
            gameObject.AddComponent<GroundCover>().Init(planet.groundCover, size);
    }

    // The planet chosen in the menu, else the one the player is on.
    public static PlanetDef CurrentPlanet() => Campaign.CurrentPlanet();

    // The material every box is copied from. An assigned material always works, because the build
    // includes everything the scene points at. The automatic ways below work in the editor, but a phone
    // build has nothing to borrow from, which is what makes the map pink.
    Material FindBaseMaterial()
    {
        if (baseMaterial != null) return baseMaterial;

        if (!Application.isEditor)
            Debug.LogWarning("MapBuilder has no Base Material assigned, so the map may be pink in this build. " +
                             "Create a material that uses Universal Render Pipeline/Lit and drag it into the Base Material slot.", this);

        // The render pipeline's own default (only available in the editor).
        var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        if (pipeline != null && pipeline.defaultMaterial != null) return pipeline.defaultMaterial;

        // Look a shader up by name (only works in a build if the shader is included in it).
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader != null) return new Material(shader);

        // Last resort: borrow from a primitive, like before.
        var temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Material borrowed = temp.GetComponent<Renderer>().sharedMaterial;
        Destroy(temp);
        return borrowed;
    }

    GameObject BuildGround()
    {
        // Top surface sits at y = 0.
        return MakeBox("Ground", new Vector3(0f, -0.1f, 0f), new Vector3(size.x, 0.2f, size.y), groundMat, true);
    }

    void BuildGrid()
    {
        float halfW = size.x * 0.5f;
        float halfH = size.y * 0.5f;
        const float lineWidth = 0.06f;
        const float lineHeight = 0.02f;

        for (float x = -halfW; x <= halfW + 0.01f; x += gridSpacing)
            MakeBox("GridLineZ", new Vector3(x, lineHeight * 0.5f, 0f),
                    new Vector3(lineWidth, lineHeight, size.y), gridMat, false);

        for (float z = -halfH; z <= halfH + 0.01f; z += gridSpacing)
            MakeBox("GridLineX", new Vector3(0f, lineHeight * 0.5f, z),
                    new Vector3(size.x, lineHeight, lineWidth), gridMat, false);
    }

    void BuildBorder()
    {
        float t = borderThickness;
        float h = wallHeight;
        float halfW = size.x * 0.5f;
        float halfH = size.y * 0.5f;

        // The front and back walls are longer so the corners are covered.
        GameObject[] walls =
        {
            MakeBox("WallFront", new Vector3(0f, h * 0.5f,  halfH + t * 0.5f), new Vector3(size.x + 2f * t, h, t), borderMat, true),
            MakeBox("WallBack",  new Vector3(0f, h * 0.5f, -halfH - t * 0.5f), new Vector3(size.x + 2f * t, h, t), borderMat, true),
            MakeBox("WallLeft",  new Vector3(-halfW - t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, size.y), borderMat, true),
            MakeBox("WallRight", new Vector3( halfW + t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, size.y), borderMat, true),
        };

        // A textured wall becomes a row of irregular rocks (UVs in metres, so the texture keeps its size).
        if (wallTextured)
            for (int i = 0; i < walls.Length; i++)
                RockWall.Build(walls[i].GetComponent<MeshFilter>(), 2f, wallMeshes);
    }

    void OnDestroy()
    {
        foreach (Mesh m in wallMeshes) if (m != null) Destroy(m);
        if (groundMat) Destroy(groundMat);
        if (gridMat) Destroy(gridMat);
        if (borderMat) Destroy(borderMat);
    }

    Material MakeMat(Material baseMat, Color color)
    {
        var m = new Material(baseMat);
        m.color = color;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);  // URP
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.1f);  // Built-in
        return m;
    }

    GameObject MakeBox(string name, Vector3 pos, Vector3 scale, Material mat, bool keepCollider)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(transform, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        if (!keepCollider)
        {
            // Grid lines are only decoration: no collider, and no cost in the shadow pass.
            Destroy(go.GetComponent<Collider>());
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        return go;
    }
}

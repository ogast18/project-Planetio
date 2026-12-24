using UnityEngine;
using UnityEngine.Rendering;

// One kind of small scenery on the ground (grass, pebbles, ...), drawn by GroundCover. Purely visual.
[System.Serializable]
public class GroundCoverType
{
    public string name;
    [Tooltip("Variants of this kind")]
    public Mesh[] meshes;
    [Tooltip("One URP Lit material with GPU instancing on")]
    public Material material;
    [Min(0f), Tooltip("Items per square metre on HIGH graphics")]
    public float perSquareMetre = 0.1f;
    public Vector2 scale = new Vector2(1f, 1.5f);
    [Tooltip("Grows only where the patch noise allows, so it leaves bare ground between")]
    public bool patches;
    [Min(1), Tooltip("Most items that grow together in one tuft")]
    public int clump = 1;
    [Range(0f, 1f), Tooltip("Share that gathers around items of the first kind in the list (pebbles around stones)")]
    public float gatherShare;
    [Range(0f, 45f), Tooltip("Random tilt in degrees")]
    public float tilt;
    [Range(0f, 90f), Tooltip("Turns the model over before anything else: 90 lays an upright branch flat")]
    public float layAngle;
    [Range(0f, 0.6f), Tooltip("Share of the height that is buried")]
    public float sink = 0.1f;
    [Min(1), Tooltip("Variants used in one map chunk. Each costs one draw call per chunk")]
    public int variantsPerChunk = 1;
}

// One kind of solid prop (boulder, scrap heap), placed by Obstacles. Part of the gameplay.
[System.Serializable]
public class ObstacleType
{
    [Tooltip("Root has the renderer and a convex MeshCollider, no Rigidbody")]
    public GameObject prefab;
    [Min(0), Tooltip("How many in each level; fewer when there is no room")]
    public int amount = 1;
    public Vector2 scale = new Vector2(0.9f, 1.2f);
    [Range(0f, 0.5f), Tooltip("Share of the height that is buried")]
    public float sink = 0.08f;
    [Tooltip("Small ones may join it, forming a group (big boulders)")]
    public bool gathers;
    [Tooltip("Placed touching one that gathers. List it after those")]
    public bool small;
}

// The look of a planet's levels: sun, sky fill and post-processing. Applied by PlanetLighting.
[System.Serializable]
public class PlanetLight
{
    [Min(0f), Tooltip("0 = this planet has no light of its own and its scenes stay as they are")]
    public float sunIntensity;
    public Color sunColor = Color.white;
    [Range(10f, 90f), Tooltip("Degrees above the horizon: lower = longer shadows")]
    public float sunElevation = 50f;
    [Range(0f, 360f), Tooltip("Compass direction the sunlight travels, 0 = away from the camera")]
    public float sunHeading = 330f;
    [Header("Ambient fill (what lights the shadows)")]
    public Color ambientSky;
    public Color ambientHorizon;
    public Color ambientGround;
    [Tooltip("Camera colour beyond the map")]
    public Color background;
    [Tooltip("Post-processing on MEDIUM and HIGH. Being an asset, it also keeps its shaders in a build")]
    public VolumeProfile profile;
}

// A big scrap heap that stands on the land around a level (only to be looked at).
[System.Serializable]
public class LandProp
{
    public Mesh mesh;
    [Tooltip("One per submesh")]
    public Material[] materials;
    public Vector2 scale = new Vector2(1.8f, 2.6f);
    [Range(0f, 0.6f), Tooltip("Share of the height that is buried")]
    public float sink = 0.12f;
}

// The look of the land around a planet's levels. Each level's shape is its own MapLand asset.
[System.Serializable]
public class PlanetLandscape
{
    [Tooltip("Planetio/Land materials; the bake copies the ground and wall textures into them")]
    public Material land;
    [Tooltip("The same without normal maps, for LOW graphics")]
    public Material landLow;
    public Material water;
    [Min(0.5f), Tooltip("World units one rock texture tile covers")]
    public float rockTileSize = 4f;
    public Color rockTint = new Color(0.93f, 0.76f, 0.6f);
    [Tooltip("Rock shapes the bake thins out and buries along the edge")]
    public Mesh[] rocks;
    public LandProp[] scrap;
    [Header("Enemy entrances (see MapLand.entrances)")]
    [Tooltip("Cave mouth models: they hold the normal mesh and the _Low one")]
    public GameObject caveMouth;
    public GameObject caveMouthBig;
    public GameObject scrapNest;
    [Tooltip("The boss's summons land in it")]
    public GameObject dropPod;
    [Tooltip("Planetio/Sky material: the sky behind the hangar. Its horizon colour is also the haze. Empty = plain background colour")]
    public Material sky;
    [Min(0f), Tooltip("Exponential (squared) fog density in the hangar; 0.01 = a light haze at 40 m, gone by 200 m")]
    public float haze = 0.01f;
}

// How a planet looks from orbit (the PLANETS page). PlanetBaker paints its maps from the upper part; after changing
// that, run Planetio > Bake Planet Maps. The air settings work at once.
[System.Serializable]
public class PlanetOrbit
{
    [Tooltip("Off = no baked map: the planet is a ball of its ground texture")]
    public bool hasMap;
    [Header("Surface (bake again after a change)")]
    [Tooltip("Another number gives other continents, ranges and storms")]
    public int seed = 4;
    [Range(0f, 0.8f), Tooltip("Share of the globe under water (the levels add their own coasts)")]
    public float seaShare = 0.14f;
    [Range(0f, 1f)] public float mountains = 0.9f;
    [Range(0f, 1f)] public float canyons = 0.9f;
    [Range(0f, 1f)] public float dunes = 0.8f;
    public Color sand = new Color(0.72f, 0.55f, 0.36f);
    public Color sandDark = new Color(0.58f, 0.38f, 0.23f);
    public Color rock = new Color(0.4f, 0.26f, 0.18f);
    public Color basalt = new Color(0.3f, 0.23f, 0.19f);
    public Color salt = new Color(0.8f, 0.72f, 0.6f);
    public Color shallow = new Color(0.13f, 0.34f, 0.36f);
    public Color deep = new Color(0.025f, 0.13f, 0.26f);
    [Header("Air (no bake needed)")]
    public Color atmosphere = new Color(0.93f, 0.68f, 0.48f);
    public Color dustColor = new Color(0.9f, 0.7f, 0.47f);
    [Range(0f, 1.5f)] public float dust = 1.1f;
    [Range(0f, 1.5f)] public float clouds = 0.45f;
    [Tooltip("Degrees per second the clouds and storms drift over the ground")]
    public float drift = 0.7f;
}

// A planet: a list of levels played in order. Winning the last one captures the planet,
// and a captured planet produces its materials every real-time hour (see Campaign).
[CreateAssetMenu(fileName = "NewPlanet", menuName = "Planetio/Planet")]
public class PlanetDef : ScriptableObject
{
    [Tooltip("Key in the save file. Filled from the asset name; do not change it after release or saved progress is lost")]
    public string id;
    public string displayName;
    [Tooltip("Menu: the glow of the planet's atmosphere. A planet without a ground material is also tinted with it")]
    public Color color = Color.white;
    public PlanetLight lighting;
    [Header("Ground")]
    [Tooltip("Textured URP Lit material for the ground of this planet's levels and of the hangar stage. Empty = MapBuilder's plain colour")]
    public Material groundMaterial;
    [Min(0.5f), Tooltip("World units one texture tile covers on the ground")]
    public float groundTileSize = 8f;
    [Tooltip("Average colour of the ground: tints track marks, wheel marks and the flying hull's dust")]
    public Color groundColor = new Color(0.62f, 0.52f, 0.38f);
    [Tooltip("Border wall around the map (textured URP Lit). Empty = the plain coloured border")]
    public Material wallMaterial;
    [Tooltip("Small scenery on the ground of the levels. The first kind is what gatherShare gathers around. Empty = bare ground")]
    public GroundCoverType[] groundCover;
    [Tooltip("Solid props of the levels, placed in this order (big ones first). Empty = none")]
    public ObstacleType[] obstacles;
    [Tooltip("Another number gives every level of this planet another obstacle layout")]
    public int obstacleSeed;

    [Tooltip("Materials and rocks of the land around the levels (used when baking MapLand assets)")]
    public PlanetLandscape landscape;
    [Tooltip("The planet as seen on the PLANETS page")]
    public PlanetOrbit orbit;

    [Tooltip("In play order. Level n unlocks when level n-1 is won")]
    public LevelDef[] levels;

    [Header("Passive income (after capture)")]
    [Tooltip("Produced for every full hour since the last claim")]
    public MaterialAmount[] incomePerHour;
    [Min(1f), Tooltip("Hours of income that pile up while the player is away")]
    public float incomeCapHours = 12f;

    void OnValidate()
    {
        if (string.IsNullOrEmpty(id)) id = name;
    }
}

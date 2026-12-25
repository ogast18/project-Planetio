using UnityEngine;
using UnityEngine.Rendering;

// Shows a level's baked land (see MapLand) and stops everything at its outline. MapBuilder adds it. The meshes are
// assets, so nothing is generated or has to be destroyed here.
public class Landscape : MonoBehaviour
{
    const float BarrierThickness = 2f;   // outwards from the outline, so a hard knockback cannot tunnel through

    MapLand land;
    MeshFilter[] chunks;
    MeshRenderer[] chunkRenderers;
    GameObject[] details;                // scrap heaps left out on LOW
    readonly System.Collections.Generic.List<Entrance> entrances = new System.Collections.Generic.List<Entrance>();
    int built = -1;

    public void Init(MapLand mapLand)
    {
        land = mapLand;
        BuildBarrier();

        PlanetLandscape look = land.planet.landscape;
        var root = new GameObject("Land").transform;
        root.SetParent(transform, false);

        int count = land.high.Length;
        chunks = new MeshFilter[count];
        chunkRenderers = new MeshRenderer[count];
        for (int i = 0; i < count; i++)
        {
            chunkRenderers[i] = Show(root, "Chunk", null, look.land);
            chunks[i] = chunkRenderers[i].GetComponent<MeshFilter>();
        }
        if (land.water != null) Show(root, "Water", land.water, look.water);

        details = new GameObject[land.scrap.Length];
        for (int i = 0; i < land.scrap.Length; i++)
        {
            LandPlacement p = land.scrap[i];
            LandProp prop = look.scrap[p.prop];
            MeshRenderer r = Show(root, "Scrap", prop.mesh, null);
            r.sharedMaterials = prop.materials;
            r.transform.localPosition = p.position;
            r.transform.localRotation = p.rotation;
            r.transform.localScale = Vector3.one * p.scale;
            if (p.detail) details[i] = r.gameObject;
        }
        BuildEntrances(root);
        Apply();
    }

    // The caves and nests enemies come out of, and the drop pods of a level with a boss.
    void BuildEntrances(Transform root)
    {
        if (land.entrances == null) return;
        var map = GetComponent<MapBuilder>();
        PlanetLandscape look = land.planet.landscape;
        bool boss = false;
        foreach (LandEntrance data in land.entrances)
        {
            GameObject model = data.kind == EntranceKind.Cave ? look.caveMouth
                             : data.kind == EntranceKind.BigCave ? look.caveMouthBig : look.scrapNest;
            if (model == null) continue;
            boss |= data.kind == EntranceKind.BigCave;

            var go = new GameObject(data.kind.ToString());
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(data.position.x, 0f, data.position.y);
            go.transform.localRotation = Quaternion.Euler(0f, data.heading, 0f);
            GameObject shown = Instantiate(model, go.transform, false);

            MeshRenderer normal = null, low = null;
            foreach (MeshRenderer r in shown.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (data.kind == EntranceKind.ScrapNest) continue;
                if (r.name.Contains("_col_")) r.gameObject.SetActive(false);   // the barrier already stops everything there
                else if (r.name.EndsWith("_Low")) low = r;
                else normal = r;
            }
            var entrance = go.AddComponent<Entrance>();
            entrance.SetCaveModels(normal, low);
            entrance.Init(map, data, land.planet.groundColor);
            entrances.Add(entrance);
        }
        if (!map.scenery || entrances.Count == 0) return;   // the hangar only shows them
        DropPod.Prepare(boss ? look.dropPod : null, land.planet.groundColor, 6);
        Vfx.Prewarm(Vfx.Kind.RoofDust, 3);
    }

    void Update()
    {
        if (built != PerformanceSettings.CurrentGraphics) Apply();   // the setting was changed live
    }

    void Apply()
    {
        built = PerformanceSettings.CurrentGraphics;
        Mesh[] meshes = built >= 2 ? land.high : land.low;
        Material material = built == 0 ? land.planet.landscape.landLow : land.planet.landscape.land;
        for (int i = 0; i < chunks.Length; i++)
        {
            chunks[i].sharedMesh = meshes[i];
            chunkRenderers[i].sharedMaterial = material;
        }
        foreach (GameObject d in details)
            if (d != null) d.SetActive(built > 0);
        foreach (Entrance e in entrances) e.SetGraphics(built, material);
    }

    // Shadows are baked into the land's vertex colours: it only receives the real ones (vehicles, obstacles).
    static MeshRenderer Show(Transform parent, string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = ShadowCastingMode.Off;
        return r;
    }

    // One box per outline segment, its inner face on the outline. Direct children of the map, like the border walls
    // were, so Obstacles does not take them for props. Drops go on the Ignore Raycast layer: they stop bodies, but
    // bullets and lines of sight (Physics.DefaultRaycastLayers) pass over them. So does the stretch inside a cave mouth.
    void BuildBarrier()
    {
        Vector2[] line = land.outline;
        for (int i = 0; i < line.Length; i++)
            AddEdge(line[i], line[(i + 1) % line.Length], land.openEdge[i], 0);
    }

    // Cuts the part inside a cave mouth out of a segment, so shots can fly into the tunnel (Entrance walls it in).
    // first: the entrances before it are already cut out.
    void AddEdge(Vector2 a, Vector2 b, bool open, int first)
    {
        if (!open && land.entrances != null)
            for (int i = first; i < land.entrances.Length; i++)
            {
                if (!InMouth(land.entrances[i], a, b, out float from, out float to)) continue;
                Vector2 p = Vector2.Lerp(a, b, from), q = Vector2.Lerp(a, b, to);
                if (from > 0f) AddEdge(a, p, false, i + 1);
                AddBox(p, q, true);
                if (to < 1f) AddEdge(q, b, false, i + 1);
                return;
            }
        AddBox(a, b, open);
    }

    // from..to (0..1 along a-b) is what lies within the width of this cave's lane, near its threshold.
    bool InMouth(LandEntrance e, Vector2 a, Vector2 b, out float from, out float to)
    {
        from = 0f;
        to = 1f;
        PlanetLandscape look = land.planet.landscape;
        GameObject model = e.kind == EntranceKind.Cave ? look.caveMouth
                         : e.kind == EntranceKind.BigCave ? look.caveMouthBig : null;
        if (model == null) return false;   // a nest, or no cave to shoot into

        float angle = e.heading * Mathf.Deg2Rad, half = Entrance.HalfWidth(e.kind);
        var forward = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
        var side = new Vector2(forward.y, -forward.x);
        float sideA = Vector2.Dot(a - e.position, side), change = Vector2.Dot(b - a, side);
        if (Mathf.Abs(change) < 0.0001f)
        {
            if (Mathf.Abs(sideA) >= half) return false;
        }
        else
        {
            float u = (-half - sideA) / change, v = (half - sideA) / change;
            from = Mathf.Max(0f, Mathf.Min(u, v));
            to = Mathf.Min(1f, Mathf.Max(u, v));
            if (from >= to) return false;
        }

        // Metres behind the pivot: the outline on the far side of the arena crosses the same lane.
        float depthA = -Vector2.Dot(a - e.position, forward), depthB = -Vector2.Dot(b - e.position, forward);
        float d0 = Mathf.Lerp(depthA, depthB, from), d1 = Mathf.Lerp(depthA, depthB, to);
        return Mathf.Min(d0, d1) >= -8f && Mathf.Max(d0, d1) <= 2f;
    }

    void AddBox(Vector2 a, Vector2 b, bool open)
    {
        Vector2 along = b - a;
        float length = along.magnitude;
        var outward = new Vector2(along.y, -along.x) / length;    // the loop is counter-clockwise
        Vector2 mid = (a + b) * 0.5f + outward * (BarrierThickness * 0.5f);

        var go = new GameObject("Edge");
        if (open) go.layer = MapBuilder.OpenEdgeLayer;
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(mid.x, 1f, mid.y);
        go.transform.localRotation = Quaternion.LookRotation(new Vector3(along.x, 0f, along.y));
        go.AddComponent<BoxCollider>().size = new Vector3(BarrierThickness, 4f, length + 0.1f);
    }
}

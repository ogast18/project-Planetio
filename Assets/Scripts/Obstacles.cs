using System.Collections.Generic;
using UnityEngine;

// Places the planet's solid props (boulders, scrap heaps) in a battle level. They are gameplay: they stop vehicles and
// bullets, give cover and make enemies walk around them, so every graphics level gets the same ones. MapBuilder adds
// it. The seed comes from the scene name and the planet, so a level always has the same layout.
// Placed in Start: walls, mud and spawners are already there (Awake / OnEnable). The execution order asks to run
// before the other Starts, but nothing depends on it: whatever was built earlier is updated after placing.
[DefaultExecutionOrder(-100)]
public class Obstacles : MonoBehaviour
{
    // Free space between a group and anything else solid: the boss is 2.2 m wide and about 3 m on the diagonal.
    public const float MinGap = 3.5f;
    const float SpawnClear = 6f;     // from a spawn point (enemies appear within 2 m of it)
    const float BaseClear = 7f;      // from the base's place in the scene
    const float VehicleClear = 5f;   // from the vehicle's place in the scene
    const float MudMargin = 0.7f;    // the lake's wet shore
    const int Attempts = 200;        // per prop; when the map has no room left it is simply not placed

    ObstacleType[] types;
    Vector2 size;
    int seed;
    readonly Collider[] hits = new Collider[16];
    readonly List<Transform> groups = new List<Transform>();   // one per big boulder, small ones join them
    readonly List<MeshCollider> groupCores = new List<MeshCollider>();
    readonly List<Vector3> keepSpawn = new List<Vector3>();
    Vector3? keepBase, keepVehicle;
    MapBuilder map;

    public void Init(ObstacleType[] obstacleTypes, Vector2 mapSize, int layoutSeed)
    {
        seed = layoutSeed;
        types = obstacleTypes;
        size = mapSize;
    }

    void Start()
    {
        map = GetComponent<MapBuilder>();
        foreach (EnemySpawner sp in EnemySpawner.All)
        {
            bool any = false;
            if (sp.spawnPoints != null)
                foreach (Transform t in sp.spawnPoints)
                    if (t != null) { keepSpawn.Add(t.position); any = true; }
            if (!any) keepSpawn.Add(sp.transform.position);
        }
        foreach (Entrance e in Entrance.All) keepSpawn.Add(e.Exit);
        if (PlayerBase.Instance != null) keepBase = PlayerBase.Instance.transform.position;
        var vehicle = FindFirstObjectByType<VehicleController>(FindObjectsInactive.Include);   // placement may hide it
        if (vehicle != null) keepVehicle = vehicle.transform.position;

        Physics.SyncTransforms();   // walls built this frame must be known to the queries
        var rng = new System.Random(GroundCover.Seed(gameObject.scene.name + "/obstacles/" + seed));

        foreach (ObstacleType type in types)
        {
            if (type == null || type.prefab == null) continue;
            var shape = type.prefab.GetComponent<MeshCollider>();
            if (shape == null || shape.sharedMesh == null)
            {
                Debug.LogWarning("Obstacle prefab '" + type.prefab.name + "' needs a MeshCollider on its root.", type.prefab);
                continue;
            }
            for (int i = 0; i < type.amount; i++)
                for (int attempt = 0; attempt < Attempts; attempt++)
                    if (TryPlace(type, shape.sharedMesh.bounds, rng)) break;
        }
        UpdateEarlierBuilt();
    }

    // NavGrid (built by the spawners) and the ground cover avoid the props if they are built later; if one of them
    // was built already, update it here.
    void UpdateEarlierBuilt()
    {
        var nav = FindFirstObjectByType<NavGrid>();
        var cover = GetComponent<GroundCover>();
        foreach (Collider c in GetComponentsInChildren<Collider>())
        {
            if (c.transform.parent == transform) continue;   // the ground and border walls; props are one level deeper
            if (nav != null) nav.RebuildArea(c.bounds);
            if (cover != null) cover.Clear(c.bounds);
        }
    }

    // One random spot; false if it breaks a rule.
    bool TryPlace(ObstacleType type, Bounds mesh, System.Random rng)
    {
        float s = Range(rng, type.scale.x, type.scale.y);
        var rot = Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f);
        Vector3 half = mesh.extents * s;
        var flat = new Vector2(half.x, half.z);
        Vector3 centre;   // of the footprint, which is not always the model's origin
        int group = -1;

        if (type.small && groups.Count > 0)
        {
            // Touching a big boulder, so the pair leaves no gap a unit could try to pass.
            group = rng.Next(groups.Count);
            MeshCollider core = groupCores[group];
            float a = Range(rng, 0f, Mathf.PI * 2f);
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Vector3 from = core.bounds.center + dir * 10f;
            from.y = 0.2f;
            centre = core.ClosestPoint(from) + dir * (Mathf.Min(half.x, half.z) * 0.6f);
        }
        else
        {
            Vector3 o = transform.position;
            centre = o + new Vector3(Range(rng, -0.5f, 0.5f) * size.x, 0f, Range(rng, -0.5f, 0.5f) * size.y);
        }
        centre.y = 0f;

        float radius = flat.magnitude;
        foreach (Vector3 p in keepSpawn)
            if (Near(centre, p, SpawnClear + radius)) return false;
        if (keepBase.HasValue && Near(centre, keepBase.Value, BaseClear + radius)) return false;
        if (keepVehicle.HasValue && Near(centre, keepVehicle.Value, VehicleClear + radius)) return false;
        if (MudZone.IsMud(centre, radius + MudMargin)) return false;

        // The footprint grown by the gap must hold nothing solid but its own group. The box starts just above the
        // ground, whose top is at y = 0. The map's edge is solid too, so this also keeps the gap to it.
        var boxCentre = new Vector3(centre.x, 0.8f, centre.z);
        var boxHalf = new Vector3(half.x + MinGap, 0.7f, half.z + MinGap);
        int n = Physics.OverlapBoxNonAlloc(boxCentre, boxHalf, hits, rot, ~0, QueryTriggerInteraction.Ignore);
        if (n == hits.Length) return false;
        for (int i = 0; i < n; i++)
        {
            if (hits[i].attachedRigidbody != null) continue;                              // moving things
            if (hits[i].GetComponentInParent<PlayerBase>() != null) continue;             // it moves; BaseClear covers it
            if (group >= 0 && hits[i].transform.parent == groups[group]) continue;
            return false;
        }
        if (map != null && !map.Contains(centre, Mathf.Min(half.x, half.z))) return false;   // beyond the edge

        Transform parent = group >= 0 ? groups[group] : new GameObject("ObstacleGroup").transform;
        if (group < 0) parent.SetParent(transform, false);

        Vector3 pos = centre - rot * new Vector3(mesh.center.x * s, 0f, mesh.center.z * s);
        pos.y = -type.sink * mesh.size.y * s;   // a little under the ground, so nothing floats
        GameObject go = Instantiate(type.prefab, pos, rot, parent);
        go.transform.localScale = Vector3.one * s;
        Physics.SyncTransforms();               // the next queries must see it

        if (group < 0 && type.gathers)
        {
            groups.Add(parent);
            groupCores.Add(go.GetComponent<MeshCollider>());
        }
        return true;
    }

    static bool Near(Vector3 a, Vector3 b, float distance)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return dx * dx + dz * dz < distance * distance;
    }

    static float Range(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);
}

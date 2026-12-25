using System.Collections.Generic;
using UnityEngine;

// One way into the arena on a level's land: a cave mouth in the mountain edge or a nest of scrap, just outside the
// outline (see MapLand.entrances). Landscape creates them. Enemies walk out along a straight lane (see Emerger) and
// queue in it; the nest also shakes, throws its lids off and puts them back when no more are coming.
public class Entrance : MonoBehaviour
{
    public static readonly List<Entrance> All = new List<Entrance>();

    // Where on the lane things are, in metres behind the model's pivot (cave: threshold, nest: hollow).
    const float CaveDepth = 7.4f, BigCaveDepth = 9.2f; // where a walker starts: behind the tunnel's back wall, so it walks out of the dark
    const float CaveEnd = 4.2f, BigCaveEnd = 5f;        // how deep the camera sees: shots stop here, and enemies can be hurt from here on
    const float CaveHalfWidth = 1.6f, BigCaveHalfWidth = 2.3f;   // of the tunnel; the rock leaves 1.5 / 2.2 free
    const float CaveHold = -0.2f, NestHold = -1.2f;     // where it waits if the exit is blocked (negative = before the pivot)

    const float ShakeTime = 0.7f, FlyTime = 0.55f, CloseTime = 0.6f, IdleToClose = 2.5f;

    enum Nest { Closed, Shaking, Open, Closing }

    public EntranceKind Kind { get; private set; }
    public Vector3 Forward { get; private set; }

    MapBuilder map;
    float depth, exit;                         // exit: metres past the pivot where the arena is
    Color dust;
    readonly List<Emerger> walkers = new List<Emerger>(16);

    // Cave: the two models of the FBX
    MeshRenderer fine, coarse;

    // Nest
    Transform[] lids;
    Vector3[] restPosition, thrownPosition;
    Quaternion[] restRotation, thrownRotation;
    Transform shaker;
    Vector3 shakerRest;
    Nest nest = Nest.Closed;
    float clock, idle, rattle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); }

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    public void Init(MapBuilder builder, LandEntrance data, Color groundColor)
    {
        map = builder;
        Kind = data.kind;
        Forward = transform.forward;
        dust = Color.Lerp(groundColor, Color.white, 0.4f);   // paler than the sand, or it does not show against it
        dust.a = 0.8f;
        depth = Kind == EntranceKind.ScrapNest ? 0f : Kind == EntranceKind.BigCave ? BigCaveDepth : CaveDepth;

        // The first point along the lane that is inside the arena.
        Vector3 p = transform.position;
        for (exit = 0f; exit < 8f && !map.Contains(p + Forward * exit, 0.2f); exit += 0.25f) { }

        if (Kind == EntranceKind.ScrapNest) InitNest();
        else BuildTunnel();
    }

    public static float HalfWidth(EntranceKind kind) => kind == EntranceKind.BigCave ? BigCaveHalfWidth : CaveHalfWidth;

    // The barrier lets shots into the mouth (see Landscape), so something has to stop them: the tunnel's two sides, and the dark.
    // A direct child of the map, like the barrier, so Obstacles does not take it for a prop.
    void BuildTunnel()
    {
        var go = new GameObject("Tunnel");
        go.transform.SetParent(map.transform, false);
        go.transform.SetPositionAndRotation(transform.position, transform.rotation);

        float half = HalfWidth(Kind), end = Kind == EntranceKind.BigCave ? BigCaveEnd : CaveEnd;
        float front = exit - 1.5f;   // at least 1 m outside the outline, so no corner reaches into the arena
        for (int side = -1; side <= 1; side += 2)
            AddBox(go, new Vector3(side * (half + 0.5f), 1f, (front - end) * 0.5f), new Vector3(1f, 4f, front + end));
        AddBox(go, new Vector3(0f, 1f, -end - 0.5f), new Vector3(2f * half + 2f, 4f, 1f));
    }

    static void AddBox(GameObject go, Vector3 centre, Vector3 size)
    {
        var box = go.AddComponent<BoxCollider>();
        box.center = centre;
        box.size = size;
    }

    public void SetCaveModels(MeshRenderer normal, MeshRenderer low)
    {
        fine = normal;
        coarse = low;
    }

    public void SetGraphics(int level, Material rock)
    {
        if (fine == null) return;
        bool low = level == 0 && coarse != null;
        fine.gameObject.SetActive(!low);
        if (coarse != null) coarse.gameObject.SetActive(low);
        Swap(fine, rock);
        if (coarse != null) Swap(coarse, rock);
    }

    // The rock slot follows the land's material; the dark lining stays.
    static void Swap(MeshRenderer r, Material rock)
    {
        Material[] m = r.sharedMaterials;
        for (int i = 0; i < m.Length; i++)
            if (m[i] != null && m[i].shader == rock.shader) m[i] = rock;
        r.sharedMaterials = m;
    }

    // ---- Who uses what -----------------------------------------------------------

    public static Entrance BigCave
    {
        get
        {
            foreach (Entrance e in All) if (e.Kind == EntranceKind.BigCave) return e;
            return null;
        }
    }

    // The nest, or the cave, whose nearest spawner is this one (null if it has none).
    public static Entrance For(EnemySpawner spawner, bool nest)
    {
        Entrance best = null;
        float bestDistance = float.MaxValue;
        foreach (Entrance e in All)
        {
            if ((e.Kind == EntranceKind.ScrapNest) != nest) continue;
            float mine = (e.transform.position - spawner.transform.position).sqrMagnitude;
            if (mine >= bestDistance) continue;
            bool closest = true;
            foreach (EnemySpawner other in EnemySpawner.All)
                if ((e.transform.position - other.transform.position).sqrMagnitude < mine) { closest = false; break; }
            if (!closest) continue;
            best = e;
            bestDistance = mine;
        }
        return best;
    }

    // ---- The lane ------------------------------------------------------------------

    public Vector3 StartPoint(float height)
    {
        Vector3 p = transform.position - Forward * depth;
        p.y = height;
        return p;
    }

    // Where a walker comes into view and can be hurt. A nest has no tunnel: only once it is out.
    public float ExposeDistance =>
        Kind == EntranceKind.ScrapNest ? float.MaxValue : depth - (Kind == EntranceKind.BigCave ? BigCaveEnd : CaveEnd);

    public float HoldDistance => depth + (Kind == EntranceKind.ScrapNest ? -NestHold : CaveHold);

    // Metres along the lane to a spot where a body of this radius stands clear of the edge.
    public float ExitDistance(float radius)
    {
        float d = exit;
        while (d < exit + 6f && !map.Contains(transform.position + Forward * d, radius + 0.2f)) d += 0.25f;
        return depth + d;
    }

    // Where enemies arrive: kept clear of the base, the obstacles and the ground cover.
    public Vector3 Exit => transform.position + Forward * (exit + 1f);

    public bool IsOpen => Kind != EntranceKind.ScrapNest || (nest == Nest.Open && clock >= FlyTime * 0.6f);

    public void Enter(Emerger e, bool isBoss)
    {
        bool quiet = walkers.Count == 0;
        walkers.Add(e);
        if (Kind == EntranceKind.ScrapNest)
        {
            if (nest == Nest.Closed || nest == Nest.Closing) StartShake();
            return;
        }

        Vector3 mouth = transform.position + Forward * 1.5f;   // past the roof rock, or the camera misses the dust
        if (isBoss)
        {
            Vfx.Play(Vfx.Kind.RoofDust, mouth + Vector3.up * 4f, dust, 2.4f);
            Vfx.Play(Vfx.Kind.RoofDust, mouth + Vector3.up * 3.2f - Forward, dust, 1.8f);
            Vfx.Play(Vfx.Kind.Dust, mouth, dust, 2.2f);
            Audio.Play(SoundBank.Instance.bossSlam, mouth);
            Audio.Play(SoundBank.Instance.wallBreak, mouth);
            CameraFollow.ShakeMain(0.25f, 1f);
        }
        else if (quiet)
        {
            Vfx.Play(Vfx.Kind.RoofDust, mouth + Vector3.up * 2.6f, dust, 1.6f);
            Vfx.Play(Vfx.Kind.Dust, mouth, dust, 1.7f);
            Audio.Play(SoundBank.Instance.wallBreak, mouth, 0.25f, 1f);
        }
    }

    public void Leave(Emerger e) { walkers.Remove(e); }

    // How far along the lane this walker may be: behind the one in front.
    public float Limit(Emerger e, float gap)
    {
        int i = walkers.IndexOf(e);
        if (i <= 0) return float.MaxValue;
        Emerger ahead = walkers[i - 1];
        return ahead.Travelled - ahead.Radius - e.Radius - gap;
    }

    // ---- The nest ------------------------------------------------------------------

    void InitNest()
    {
        var found = new List<Transform>();
        foreach (Transform t in GetComponentsInChildren<Transform>())
        {
            if (t.name.Contains("_Lid_")) found.Add(t);
            else if (t.name.EndsWith("_Base")) shaker = t;
        }
        lids = found.ToArray();
        if (shaker != null) shakerRest = shaker.position;
        restPosition = new Vector3[lids.Length];
        thrownPosition = new Vector3[lids.Length];
        restRotation = new Quaternion[lids.Length];
        thrownRotation = new Quaternion[lids.Length];

        var rng = new System.Random(7);
        Vector3 side = new Vector3(Forward.z, 0f, -Forward.x);
        for (int i = 0; i < lids.Length; i++)
        {
            restPosition[i] = lids[i].position;
            restRotation[i] = lids[i].rotation;

            // Outwards from the middle and never across the gap the machines drive out of.
            Vector3 away = restPosition[i] - transform.position;
            float x = Vector3.Dot(away, side), z = Vector3.Dot(away, Forward);
            if (Mathf.Abs(x) < 0.3f) x = i % 2 == 0 ? 1f : -1f;
            float angle = Mathf.Atan2(x, Mathf.Min(z, Mathf.Abs(x) * 0.3f));
            Vector3 dir = side * Mathf.Sin(angle) + Forward * Mathf.Cos(angle);
            thrownPosition[i] = transform.position + dir * (2.2f + 0.6f * (float)rng.NextDouble());
            thrownPosition[i].y = 0.2f;
            // Tipped flat (the door leans, the rest lies roughly level) and spun about the vertical.
            Quaternion flat = lids[i].name.EndsWith("Door") ? Quaternion.AngleAxis(-66f, side) : Quaternion.identity;
            thrownRotation[i] = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f) * flat * restRotation[i];
        }
    }

    void StartShake()
    {
        nest = Nest.Shaking;
        clock = 0f;
        rattle = 0f;
    }

    void Update()
    {
        if (lids == null) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        clock += dt;
        Vector3 centre = transform.position;

        switch (nest)
        {
            case Nest.Shaking:
            {
                float k = Mathf.Clamp01(clock / ShakeTime);
                Jitter(k);
                rattle -= dt;
                if (rattle <= 0f)
                {
                    rattle = Mathf.Lerp(0.22f, 0.08f, k);
                    Audio.Play(SoundBank.Instance.bulletHitMetal, centre, 0.3f + 0.4f * k);
                    Vfx.Play(Vfx.Kind.Dust, centre + Random.insideUnitSphere * 1.6f, dust, 0.6f);
                }
                if (clock < ShakeTime) break;
                Jitter(0f);
                nest = Nest.Open;
                clock = idle = 0f;
                Audio.Play(SoundBank.Instance.wallBreak, centre, 0.8f);
                Vfx.Play(Vfx.Kind.DustRing, centre + Vector3.up * 0.2f, dust, 1.8f);
                Vfx.Play(Vfx.Kind.Dust, centre + Vector3.up * 0.6f, dust, 1.6f);
                break;
            }
            case Nest.Open:
            {
                if (clock < FlyTime + dt) Fly(Mathf.Clamp01(clock / FlyTime), 1.6f);
                idle = walkers.Count > 0 ? 0f : idle + dt;
                if (idle < IdleToClose) break;
                nest = Nest.Closing;
                clock = 0f;
                break;
            }
            case Nest.Closing:
            {
                float k = Mathf.Clamp01(clock / CloseTime);
                Fly(1f - k, 0.6f);
                if (k < 1f) break;
                nest = Nest.Closed;
                Audio.Play(SoundBank.Instance.bulletHitMetal, centre, 0.6f);
                Vfx.Play(Vfx.Kind.Dust, centre, dust, 1.2f);
                break;
            }
        }
    }

    // k 0 = closed, 1 = thrown off.
    void Fly(float k, float height)
    {
        for (int i = 0; i < lids.Length; i++)
        {
            Vector3 p = Vector3.Lerp(restPosition[i], thrownPosition[i], k);
            p.y += 4f * height * k * (1f - k);
            lids[i].SetPositionAndRotation(p, Quaternion.Slerp(restRotation[i], thrownRotation[i], k));
        }
    }

    // Growing rattle of the whole heap; 0 puts everything back.
    void Jitter(float amount)
    {
        for (int i = 0; i < lids.Length; i++)
            lids[i].SetPositionAndRotation(restPosition[i] + Random.insideUnitSphere * (0.09f * amount),
                Quaternion.Euler(Random.insideUnitSphere * (7f * amount)) * restRotation[i]);
        if (shaker != null) shaker.position = shakerRest + Random.insideUnitSphere * (0.04f * amount);
    }
}

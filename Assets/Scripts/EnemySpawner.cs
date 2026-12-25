using System.Collections.Generic;
using UnityEngine;

// Spawns enemies over time. Spawns a fixed number in total (then the level can be won),
// or keeps going forever if Total Enemies is 0.
// Each spawn picks one of the Enemy Types at random; a higher weight means it is picked more often.
// If a WaveManager is in the scene, it takes over: it starts each wave on every spawner
// (with that wave's count, speed, enemy mix and strength) and the spawner waits in between.
// Put this on an empty object on the far side of the map from the base.
public class EnemySpawner : MonoBehaviour
{
    public static readonly List<EnemySpawner> All = new List<EnemySpawner>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); map = null; }

    [System.Serializable]
    public class EnemyType
    {
        public GameObject prefab;           // e.g. the Warrior, Thrower or Detonator prefab
        [Min(0)] public float weight = 1f;  // 0 = never picked; 2 = twice as likely as 1
    }

    [Header("References")]
    public EnemyType[] enemyTypes;          // the mix of enemies this spawner can create
    public Transform[] spawnPoints;         // optional: if empty, it spawns around this object

    [Header("Spawning (tune these)")]
    public int totalEnemies = 15;           // how many it spawns in total (0 = endless, no victory)
    public float firstDelay = 2f;           // seconds before the first enemy
    public float interval = 4f;             // seconds between enemies
    public int maxAlive = 5;                // it waits when this many of its enemies are alive
    public float spawnRadius = 4f;          // random spread around the spawn point

    [Header("Waves (set by the WaveManager, no need to touch)")]
    public bool waveControlled;             // true = waits for the WaveManager to start each wave

    // Enemies of this spawner that have not died yet. Dead ones are switched off and reused by the GameObjectPool
    // (possibly by another spawner), so "alive" is tracked through the Died event, not by checking for null.
    readonly List<Health> spawned = new List<Health>();
    float timer;
    int spawnedTotal;
    Entrance cave, nest;                    // this spawner's ways in (null = in the open around it)
    bool entrancesFound;

    // Wave state
    bool waveRunning;
    float waveHealth = 1f, waveDamage = 1f;
    EnemyType[] waveTypes;                  // this wave's own mix (null = use Enemy Types)

    // While true the spawner never reports "finished" (so the level isn't won between waves).
    public bool KeepOpen { get; set; }

    // Enemies of this spawner that are alive right now.
    public int Alive
    {
        get { return spawned.Count; }
    }

    // Enemies still to be defeated: not spawned yet plus alive (0 when endless).
    public int Remaining
    {
        get { return totalEnemies > 0 ? (totalEnemies - spawnedTotal) + Alive : 0; }
    }

    // Everything has been spawned and defeated.
    public bool IsFinished
    {
        get { return !KeepOpen && totalEnemies > 0 && spawnedTotal >= totalEnemies && Alive == 0; }
    }

    // The current wave has been spawned and defeated.
    public bool WaveDone
    {
        get { return waveRunning && spawnedTotal >= totalEnemies && Alive == 0; }
    }

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void Start()
    {
        timer = firstDelay;

        // Build the pathfinding grid now, while the level loads, instead of when the first enemy appears.
        _ = NavGrid.Instance;
    }

    // Called by the WaveManager at the start of every wave.
    public void BeginWave(int count, float newInterval, int newMaxAlive,
                          float healthMultiplier, float damageMultiplier, EnemyType[] typesOverride)
    {
        waveControlled = true;
        waveRunning = true;

        totalEnemies = Mathf.Max(1, count);   // 0 would mean "endless"
        spawnedTotal = 0;
        interval = newInterval;
        maxAlive = newMaxAlive;

        waveHealth = healthMultiplier;
        waveDamage = damageMultiplier;
        waveTypes = typesOverride;

        timer = 0.5f;
    }

    void Update()
    {
        if (waveControlled && !waveRunning) return;                     // waiting for the next wave
        if (totalEnemies > 0 && spawnedTotal >= totalEnemies) return;   // all spawned

        timer -= Time.deltaTime;
        if (timer > 0f) return;

        // Full: keep waiting, and spawn as soon as there is room.
        if (spawned.Count >= maxAlive) return;

        Spawn();
        timer = interval;
    }

    // Forget an enemy that has died.
    void OnEnemyDied(Health h)
    {
        h.Died -= OnEnemyDied;
        spawned.Remove(h);
    }

    // Picks one prefab from the enemy mix by weight.
    GameObject PickPrefab()
    {
        EnemyType[] types = (waveTypes != null && waveTypes.Length > 0) ? waveTypes : enemyTypes;

        float total = 0f;
        GameObject last = null;

        if (types != null)
        {
            foreach (EnemyType t in types)
            {
                if (t == null || t.prefab == null || t.weight <= 0f) continue;
                total += t.weight;
                last = t.prefab;
            }
        }

        if (total <= 0f) return null;

        float roll = Random.value * total;
        foreach (EnemyType t in types)
        {
            if (t == null || t.prefab == null || t.weight <= 0f) continue;
            roll -= t.weight;
            if (roll <= 0f) return t.prefab;
        }
        return last;   // only reached by rounding at the very end
    }

    const float SpawnGap = 0.5f;            // free space left between a new unit and the others
    const int ClearPasses = 4;              // moving out of one unit can move the point into another
    const int SpawnTries = 24;              // spots tried around the requested one; between walls most of them fail
    static readonly Collider[] spawnHits = new Collider[32];
    static MapBuilder map;

    // Moves a spawn point so the new unit does not appear inside the vehicle, the base, another enemy, the boss,
    // a wall or an obstacle, or outside the map. Units that start inside each other push against each other (both set
    // their velocity every step) and neither can move.
    // Call it before GameObjectPool.Get: the new unit is still off then, so it is not in Health.All and cannot count
    // against itself.
    public static Vector3 ClearSpawn(Vector3 pos, GameObject prefab) =>
        ClearSpawn(pos, prefab.TryGetComponent(out Health ph) ? ph.radius : 0.6f);

    public static Vector3 ClearSpawn(Vector3 pos, float own)
    {
        Vector3 candidate = pos;
        Vector3 fallback = pos;
        bool haveFallback = false;

        for (int i = 0; i < SpawnTries; i++)
        {
            bool clearOfUnits = PushOutOfUnits(ref candidate, own);
            if (IsOpenGround(candidate, own))
            {
                if (clearOfUnits) return candidate;
                // Crowded but not in a wall: units can be pushed apart, a wall cannot.
                if (!haveFallback) { fallback = candidate; haveFallback = true; }
            }

            // Try somewhere else around the requested point, a bit farther each time.
            Vector2 r = Random.insideUnitCircle.normalized * (own + 0.25f * (i + 1));
            candidate = new Vector3(pos.x + r.x, pos.y, pos.z + r.y);
        }
        return fallback;
    }

    // For an enemy about to step out of its entrance: inside the map and not on top of anyone who is already out.
    public static bool IsClear(Vector3 pos, float own)
    {
        if (map == null) map = FindFirstObjectByType<MapBuilder>();
        if (map != null && !map.Contains(pos, own)) return false;

        for (int i = 0; i < Health.All.Count; i++)
        {
            Health h = Health.All[i];
            if (h.team == Team.Neutral || !h.IsAlive || h.untouchable) continue;

            float x = pos.x - h.transform.position.x, z = pos.z - h.transform.position.z, clear = h.radius + own;
            if (x * x + z * z < clear * clear) return false;
        }
        return true;
    }

    // For an enemy that walks there with its colliders off: a free destination is not enough, it may be behind a wall.
    public static bool HasClearWay(Vector3 from, Vector3 to, float own)
    {
        Vector3 d = to - from;
        d.y = 0f;
        int steps = Mathf.Max(1, Mathf.CeilToInt(d.magnitude / Mathf.Max(own, 0.3f)));
        for (int i = 1; i <= steps; i++)
            if (!IsOpenGround(from + d * ((float)i / steps), own)) return false;
        return true;
    }

    // False if it was still overlapping something after the last pass.
    static bool PushOutOfUnits(ref Vector3 pos, float own)
    {
        for (int pass = 0; pass < ClearPasses; pass++)
        {
            bool moved = false;
            for (int i = 0; i < Health.All.Count; i++)
            {
                Health h = Health.All[i];
                if (h.team == Team.Neutral || !h.IsAlive) continue;   // breakable walls are handled as walls

                Vector3 d = pos - h.transform.position;
                d.y = 0f;
                float clear = h.radius + own + SpawnGap;
                if (d.sqrMagnitude >= clear * clear) continue;
                if (d.sqrMagnitude < 0.0001f) { Vector2 r = Random.insideUnitCircle.normalized; d = new Vector3(r.x, 0f, r.y); }

                // A hair farther than needed, so rounding does not count it as still overlapping.
                Vector3 p = h.transform.position + d.normalized * (clear + 0.01f);
                pos.x = p.x;
                pos.z = p.z;
                moved = true;
            }
            if (!moved) return true;
        }
        return false;
    }

    // Inside the map and not touching anything fixed (no Rigidbody: walls, obstacles, the base).
    static bool IsOpenGround(Vector3 pos, float own)
    {
        if (map == null) map = FindFirstObjectByType<MapBuilder>();
        if (map != null && !map.Contains(pos, own)) return false;

        // From 0.2 to 1.8 m, so the ground (its top is at y = 0) does not count.
        int n = Physics.OverlapBoxNonAlloc(new Vector3(pos.x, 1f, pos.z), new Vector3(own, 0.8f, own), spawnHits,
                                           Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        if (n == spawnHits.Length) return false;   // too crowded to tell
        for (int i = 0; i < n; i++)
            if (spawnHits[i].attachedRigidbody == null) return false;
        return true;
    }

    void Spawn()
    {
        GameObject prefab = PickPrefab();
        if (prefab == null) return;

        if (!entrancesFound)
        {
            entrancesFound = true;
            cave = Entrance.For(this, false);
            nest = Entrance.For(this, true);
        }
        // Machines that blow up burst out of the scrap, everything else walks out of the cave.
        bool kamikaze = prefab.TryGetComponent(out EnemyController kind) && kind.stats != null
                        && kind.stats.attackType == EnemyStats.AttackType.Kamikaze;
        Entrance entrance = kamikaze && nest != null ? nest : cave != null ? cave : nest;

        float y = prefab.transform.position.y;   // keep the height saved in the prefab
        Vector3 pos;
        if (entrance != null) pos = entrance.StartPoint(y);
        else
        {
            Transform p = (spawnPoints != null && spawnPoints.Length > 0)
                ? spawnPoints[Random.Range(0, spawnPoints.Length)]
                : transform;
            Vector2 offset = Random.insideUnitCircle * spawnRadius;
            pos = ClearSpawn(new Vector3(p.position.x + offset.x, y, p.position.z + offset.y), prefab);
        }

        GameObject enemy = GameObjectPool.Get(prefab, pos, Quaternion.identity);

        // Later waves are stronger.
        if (waveControlled)
        {
            EnemyController ec = enemy.GetComponent<EnemyController>();
            if (ec != null) ec.SetScaling(waveHealth, waveDamage);
        }

        Health health = enemy.GetComponent<Health>();
        if (health != null)
        {
            health.Died += OnEnemyDied;
            spawned.Add(health);
        }
        else
        {
            Debug.LogError("Enemy prefab '" + prefab.name + "' has no Health component, so it can never be defeated.", prefab);
        }
        if (entrance != null) Emerger.For(enemy).Walk(entrance, false);   // after the scaling: it decides the speed
        spawnedTotal++;
    }
}

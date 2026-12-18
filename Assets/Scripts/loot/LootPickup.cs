using UnityEngine;

// A drop lying on the ground. The vehicle pulls it in when close (the magnet) and collects it when very close.
// Vanishes after a while, blinking at the end. Pickups come from the GameObjectPool, so Setup resets everything.
// Looks come from one shared look-up: the color goes in through a MaterialPropertyBlock, so there are no material copies.
public class LootPickup : MonoBehaviour
{
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly Color BlueprintColor = new Color(0.3f, 0.6f, 1f);
    const float BlueprintScale = 1.6f;
    const float BobHeight = 0.12f, BobSpeed = 3f, SpinSpeed = 120f;

    static MaterialPropertyBlock block;
    static GameObject fallbackPrefab;
    static Transform vehicle;
    static float nextVehicleSearch;

    LootMaterial material;
    int amount;
    Blueprint blueprint;

    LootSettings cfg;
    Renderer rend;
    Vector3 prefabScale;
    bool cached;
    Vector3 basePos;
    float age, phase;
    float life;            // seconds on the ground while fighting: runs the expiry (age keeps the bobbing going)

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { block = null; fallbackPrefab = null; vehicle = null; nextVehicleSearch = 0f; }

    // ---- Spawning --------------------------------------------------------------------

    // Rolls the enemy's drops and puts them on the ground around where it died. One pickup per material type
    // (with an amount), one per blueprint.
    public static void Drop(EnemyStats stats, Vector3 position)
    {
        // Installed base attributes (Salvage Scanner) raise every drop chance.
        float luck = PlayerBase.Instance != null ? PlayerBase.Instance.Current.lootChanceMultiplier : 1f;

        MaterialDrop[] drops = stats.materialDrops;
        if (drops != null)
            for (int i = 0; i < drops.Length; i++)
            {
                MaterialDrop d = drops[i];
                if (d == null || d.material == null || Random.value >= d.chance * luck) continue;
                Spawn(position).Setup(d.material, Random.Range(d.min, Mathf.Max(d.min, d.max) + 1));
            }

        Blueprint[] list = stats.blueprints;
        if (list != null && list.Length > 0 && Random.value < stats.blueprintChance * luck)
        {
            // Only blueprints the player can use next (see Progression.CanDrop). Counted first, then picked by
            // index, so nothing is allocated.
            int eligible = 0;
            for (int i = 0; i < list.Length; i++)
                if (list[i] != null && Progression.CanDrop(list[i])) eligible++;
            if (eligible == 0) return;

            int pick = Random.Range(0, eligible);
            int first = -1;
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] == null || !Progression.CanDrop(list[i])) continue;
                if (pick-- == 0) { Spawn(position).Setup(list[i]); first = i; break; }
            }

            // Bosses: a chance of a second blueprint, never the same one twice.
            if (eligible > 1 && Random.value < stats.secondBlueprintChance)
            {
                pick = Random.Range(0, eligible - 1);
                for (int i = 0; i < list.Length; i++)
                {
                    if (i == first || list[i] == null || !Progression.CanDrop(list[i])) continue;
                    if (pick-- == 0) { Spawn(position).Setup(list[i]); break; }
                }
            }
        }
    }

    static LootPickup Spawn(Vector3 position)
    {
        LootSettings s = LootSettings.Instance;
        Vector2 offset = Random.insideUnitCircle * s.scatter;
        GameObject prefab = s.pickupPrefab != null ? s.pickupPrefab : Fallback();
        GameObject go = GameObjectPool.Get(prefab, position + new Vector3(offset.x, 0f, offset.y), Quaternion.identity);
        // A prefab without the script still works: it is added once, and stays on the pooled object.
        if (!go.TryGetComponent(out LootPickup p)) p = go.AddComponent<LootPickup>();
        return p;
    }

    // Used when no pickup prefab is set: a small cube with the default material (the color is set per pickup).
    // Kept switched off so the template itself is never seen; the pool's copies are switched on in Setup.
    static GameObject Fallback()
    {
        if (fallbackPrefab == null)
        {
            fallbackPrefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fallbackPrefab.name = "Loot Pickup Template";
            fallbackPrefab.transform.localScale = Vector3.one * 0.4f;
            Destroy(fallbackPrefab.GetComponent<Collider>());   // nothing should bump into it
            fallbackPrefab.SetActive(false);
        }
        return fallbackPrefab;
    }

    // ---- Setup -----------------------------------------------------------------------

    void Setup(LootMaterial m, int count)
    {
        material = m;
        amount = count;
        blueprint = null;
        Begin(m.color, 1f);
    }

    void Setup(Blueprint b)
    {
        material = null;
        blueprint = b;
        Begin(BlueprintColor, BlueprintScale);   // bigger, so it stands out from materials
    }

    void Begin(Color color, float scale)
    {
        if (!cached)
        {
            rend = GetComponentInChildren<Renderer>(true);
            prefabScale = transform.localScale;
            cached = true;
        }
        cfg = LootSettings.Instance;
        transform.localScale = prefabScale * scale;
        basePos = transform.position;
        age = life = 0f;
        phase = Random.value * 6.2832f;

        if (rend != null)
        {
            if (block == null) block = new MaterialPropertyBlock();
            rend.enabled = true;
            rend.GetPropertyBlock(block);
            block.SetColor(BaseColorId, color);
            rend.SetPropertyBlock(block);
        }
        if (!gameObject.activeSelf) gameObject.SetActive(true);
    }

    // ---- Life ------------------------------------------------------------------------

    void Update()
    {
        float dt = Time.deltaTime;
        age += dt;

        // Once the area is clear the pickups wait for the player: the life clock stops and the blinking ends.
        if (GameManager.AreaClear)
        {
            if (rend != null) rend.enabled = true;
        }
        else
        {
            life += dt;
            if (life >= cfg.lifetime) { Release(); return; }

            // Blink (about 5 times a second) in the last seconds.
            if (rend != null) rend.enabled = cfg.lifetime - life > cfg.blinkTime || ((int)(life * 10f) & 1) == 0;
        }

        Transform v = Vehicle();
        if (v != null)
        {
            Vector3 to = v.position - basePos;
            to.y = 0f;
            float sqr = to.sqrMagnitude;
            if (sqr <= cfg.collectRadius * cfg.collectRadius) { Collect(); return; }
            if (sqr <= cfg.magnetRadius * cfg.magnetRadius)
                basePos = Vector3.MoveTowards(basePos, new Vector3(v.position.x, basePos.y, v.position.z), cfg.magnetSpeed * dt);
        }

        transform.SetPositionAndRotation(
            basePos + Vector3.up * (Mathf.Sin(age * BobSpeed + phase) * BobHeight),
            Quaternion.Euler(0f, age * SpinSpeed, 0f));
    }

    void Collect()
    {
        SoundBank bank = SoundBank.Instance;
        Vector3 at = transform.position;
        if (blueprint != null)
        {
            RoundLoot.Add(blueprint);
            Audio.Play(bank.pickupBlueprint, at);
            Haptics.Pulse(30);
        }
        else
        {
            RoundLoot.Add(material, amount);
            Audio.Play(bank.pickupMaterial, at);
        }
        Release();
    }

    void Release()
    {
        if (!GameObjectPool.Release(gameObject)) Destroy(gameObject);
    }

    // The vehicle, found once and cached (looked for at most once a second until it exists). Only an active
    // vehicle collects: it is hidden during base placement.
    static Transform Vehicle()
    {
        if (vehicle == null && Time.time >= nextVehicleSearch)
        {
            nextVehicleSearch = Time.time + 1f;
            VehicleController vc = FindFirstObjectByType<VehicleController>();
            vehicle = vc != null ? vc.transform : null;
        }
        return vehicle != null && vehicle.gameObject.activeInHierarchy ? vehicle : null;
    }
}

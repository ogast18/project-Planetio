using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The abilities of the final boss. It walks and hits like any enemy (EnemyController does that); this adds:
//  - Slam: a red circle shows on the ground, and a moment later everything inside it takes damage and is shoved away.
//  - Summon: now and then it calls a few enemies around itself. They die with the boss, so the level can end.
// It also shows a health bar at the top of the screen while it lives.
// Put this on the boss prefab (a scaled-up copy of an enemy prefab with its own EnemyStats asset).
[RequireComponent(typeof(EnemyController))]
public class Boss : MonoBehaviour
{
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    const float TelegraphY = 0.05f;        // shortcut: assumes the ground is at y = 0, change if levels get height
    const float TargetCheckInterval = 0.2f;

    [Header("Slam")]
    [Min(0.1f), Tooltip("Seconds between slams")] public float slamInterval = 6f;
    [Min(0.1f), Tooltip("Radius of the slam, measured to the edge of what it hits")] public float slamRadius = 4f;
    [Min(0f), Tooltip("Damage to everything of the other team (walls too) inside the radius")] public float slamDamage = 40f;
    [Min(0f), Tooltip("How hard it shoves what it hits")] public float slamKnockback = 8f;
    [Min(0.1f), Tooltip("Seconds the red circle shows before the hit")] public float slamWindup = 0.8f;
    [Min(0f), Tooltip("A slam only starts when the vehicle or the base edge is this close")] public float slamTriggerRange = 4.5f;

    [Header("Summon")]
    [Min(0.1f), Tooltip("Seconds between summons")] public float summonInterval = 12f;
    [Min(1), Tooltip("Enemies per summon")] public int summonCount = 2;
    [Tooltip("Enemy prefabs to pick from at random (e.g. Warrior, Detonator)")] public GameObject[] summonPrefabs;
    [Min(0f), Tooltip("Summoned enemies appear this far around the boss")] public float summonRadius = 3f;

    [Header("Health bar")]
    public string displayName = "Boss";

    EnemyController controller;
    Health health;
    Transform telegraph;

    float slamTimer, summonTimer, checkTimer;
    float windup;                          // seconds left of the slam windup; 0 = not winding up
    Vector3 slamCenter;
    readonly List<Health> summons = new List<Health>();

    RectTransform barRoot, barFill;

    void Awake()
    {
        controller = GetComponent<EnemyController>();
        health = GetComponent<Health>();

        // Flat red disc, not parented: the boss prefab is scaled, and this one needs a world size.
        GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disc.name = "Boss Slam Telegraph";
        Destroy(disc.GetComponent<Collider>());
        telegraph = disc.transform;
        Renderer r = disc.GetComponent<Renderer>();

        // Same material as the boss (shared, no transparency); only the color differs, through a property block.
        Renderer own = GetComponentInChildren<Renderer>();
        if (own != null) r.sharedMaterial = own.sharedMaterial;
        var block = new MaterialPropertyBlock();
        block.SetColor(BaseColorId, new Color(0.9f, 0.1f, 0.05f));
        r.SetPropertyBlock(block);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        disc.SetActive(false);
    }

    void OnDestroy()
    {
        if (telegraph != null) Destroy(telegraph.gameObject);
        if (barRoot != null) Destroy(barRoot.gameObject);
    }

    // Runs on every spawn, so a boss reused from the GameObjectPool starts clean.
    void OnEnable()
    {
        slamTimer = slamInterval;
        summonTimer = summonInterval;
        checkTimer = 0f;
        windup = 0f;
        summons.Clear();

        if (health != null)
        {
            health.Damaged += OnDamaged;
            health.Died += OnDied;
        }
        BuildBar();
    }

    void OnDisable()
    {
        if (health != null)
        {
            health.Damaged -= OnDamaged;
            health.Died -= OnDied;
        }
        if (telegraph != null) telegraph.gameObject.SetActive(false);
        if (barRoot != null) Destroy(barRoot.gameObject);
        barRoot = barFill = null;
    }

    void OnDied(Health h)
    {
        windup = 0f;
        telegraph.gameObject.SetActive(false);

        // Backwards: each Kill removes that entry from the list through OnSummonDied.
        for (int i = summons.Count - 1; i >= 0; i--) summons[i].Kill();
        summons.Clear();
    }

    void OnSummonDied(Health h)
    {
        h.Died -= OnSummonDied;
        summons.Remove(h);
    }

    void Update()
    {
        if (health == null || !health.IsAlive) return;

        float dt = Time.deltaTime;

        if (windup > 0f)
        {
            windup -= dt;
            float t = 1f - Mathf.Max(0f, windup) / slamWindup;   // 0 -> 1: the circle grows until the hit
            float size = slamRadius * 2f * t;
            telegraph.localScale = new Vector3(size, 0.01f, size);
            if (windup <= 0f) Slam();
        }
        else
        {
            slamTimer -= dt;
            if (slamTimer <= 0f)
            {
                checkTimer -= dt;
                if (checkTimer <= 0f)
                {
                    checkTimer = TargetCheckInterval;
                    if (TargetInRange()) StartSlam();
                }
            }
        }

        summonTimer -= dt;
        if (summonTimer <= 0f)
        {
            summonTimer = summonInterval;
            Summon();
        }
    }

    // ---- Slam ----------------------------------------------------------------------

    // The vehicle or the base (anything of the other team that is not neutral) close enough, edge to edge.
    bool TargetInRange()
    {
        Vector3 center = transform.position;
        for (int i = 0; i < Health.All.Count; i++)
        {
            Health h = Health.All[i];
            if (h == health || h.team == health.team || h.team == Team.Neutral || !h.IsAlive) continue;

            Vector3 d = h.transform.position - center;
            d.y = 0f;
            if (d.magnitude - h.radius <= slamTriggerRange) return true;
        }
        return false;
    }

    void StartSlam()
    {
        windup = slamWindup;
        slamCenter = transform.position;
        telegraph.SetPositionAndRotation(new Vector3(slamCenter.x, TelegraphY, slamCenter.z), Quaternion.identity);
        telegraph.localScale = new Vector3(0f, 0.01f, 0f);
        telegraph.gameObject.SetActive(true);
    }

    // Same distance math as EnemyController.Explode: everything not on our team, walls included.
    void Slam()
    {
        telegraph.gameObject.SetActive(false);
        slamTimer = slamInterval;

        for (int i = Health.All.Count - 1; i >= 0; i--)
        {
            Health h = Health.All[i];
            if (h == health || h.team == health.team || !h.IsAlive) continue;

            Vector3 d = h.transform.position - slamCenter;
            d.y = 0f;
            float dist = d.magnitude;
            if (dist - h.radius > slamRadius) continue;

            // The vehicle ignores the Pushed event, so shove any free Rigidbody directly. Done before the damage,
            // because a killing hit may switch the object off.
            // shortcut: TryGetComponent on each hit object, fine because a slam is rare.
            if (dist > 0.001f && h.TryGetComponent(out Rigidbody rb) && !rb.isKinematic)
                rb.AddForce(d / dist * slamKnockback, ForceMode.VelocityChange);

            h.TakeDamage(slamDamage, d, slamKnockback);
        }
    }

    // ---- Summon --------------------------------------------------------------------

    void Summon()
    {
        if (summonPrefabs == null || summonPrefabs.Length == 0) return;

        for (int n = 0; n < summonCount; n++)
        {
            GameObject prefab = summonPrefabs[Random.Range(0, summonPrefabs.Length)];
            if (prefab == null) continue;

            Vector2 o = Random.insideUnitCircle * summonRadius;
            Vector3 pos = new Vector3(transform.position.x + o.x, prefab.transform.position.y, transform.position.z + o.y);
            GameObject go = GameObjectPool.Get(prefab, pos, Quaternion.identity);

            if (go.TryGetComponent(out EnemyController ec)) ec.SetScaling(controller.healthMultiplier, controller.damageMultiplier);

            if (go.TryGetComponent(out Health h))
            {
                h.Died += OnSummonDied;
                summons.Add(h);
            }
        }
    }

    // ---- Health bar (built in code, updated only when the boss is hit) -----------------------

    void BuildBar()
    {
        // No clicks anywhere: NewPanel and NewText leave raycastTarget off.
        barRoot = UIKit.NewCanvas("Boss Bar", null, 80);

        RectTransform back = UIKit.NewPanel(barRoot, "Back", new Color(0.1f, 0.1f, 0.12f, 0.9f));
        UIKit.Anchor(back, 0.25f, 0.92f, 0.75f, 0.95f);

        barFill = UIKit.NewPanel(back, "Fill", new Color(0.8f, 0.1f, 0.1f));

        Text label = UIKit.NewText(barRoot, displayName, 36, TextAnchor.LowerCenter);
        UIKit.Anchor(label.rectTransform, 0.25f, 0.95f, 0.75f, 0.99f);

        UpdateBar();
    }

    void OnDamaged(float amount) { UpdateBar(); }

    void UpdateBar()
    {
        if (barFill == null || health == null) return;
        float f = health.maxHealth > 0f ? Mathf.Clamp01(health.Current / health.maxHealth) : 0f;
        barFill.anchorMax = new Vector2(f, 1f);
    }
}
